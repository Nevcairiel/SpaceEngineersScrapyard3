# Content elements

<!-- Made from the schema of the content by projects/ContentSchema. Don't edit it here. -->

Every element that you can write in a content file, with its attributes. This page is for looking things up. To begin, read [Start a content mod](Start-a-content-mod.md). The [glossary](Home.md#glossary) explains words such as *slot* and *parent*. [Structures](Structures.md) explains [the *box* and the *pivot*](Structures.md#the-pivot-and-the-box) of a grid, and [static and dynamic grids](Structures.md#static-and-dynamic-grids).

Your XML editor can show the same texts while you write: see [Connect an editor](Start-a-content-mod.md#connect-an-editor).

What is said under *If it has a mistake* is also true for a mistake in one of the attributes, unless that attribute says something else.

| Element | What it is |
| --- | --- |
| [`ScrapyardManifest`](#scrapyardmanifest) | The first element of the file Scrapyard/Manifest.xml. This file makes your mod a content mod. |
| [`ScrapyardContent`](#scrapyardcontent) | The first element of every file that the manifest lists. |
| [`File`](#file) | Names another file with content. |
| [`Defaults`](#defaults) | Values for your whole mod. They are used wherever you write nothing else. |
| [`StructureProfile`](#structureprofile) | A named set of values that several structures can share. |
| [`SlotProfile`](#slotprofile) | A named set of values that several slots can share. It can also hold one placement: Scatter, Pinned or Line. |
| [`Structure`](#structure) | A building or vehicle, made from a prefab. |
| [`Pool`](#pool) | A list of things that can spawn. One of its entries is picked at random. |
| [`Theme`](#theme) | A whole cluster: an anchor in the middle, and slots around it. |
| [`LootRules`](#lootrules) | A named set of rules that fill containers with loot. |
| [`DatapadSet`](#datapadset) | A named set of texts for datapads, which players can find as loot. |
| [`ProcessingRules`](#processingrules) | A named set of rules that change a prefab when it spawns. |
| [`Pose`](#pose-in-structureprofile) in StructureProfile | One way the grid can lie, such as on its side. If you write several, each grid picks one at random. |
| [`Pose`](#pose-in-structure) in Structure | One way the grid can lie, such as on its side. If you write several, each grid picks one at random. |
| [`Pose`](#pose-in-entry) in Entry | One way the grid can lie, such as on its side. If you write several, each grid picks one at random. |
| [`Entry`](#entry-in-pool) in Pool | One of the things that can spawn. If there are several entries, one is picked at random for each grid. |
| [`Entry`](#entry-in-slot-and-anchor) in Slot and Anchor | One of the things that can spawn. If there are several entries, one is picked at random for each grid. |
| [`Signal`](#signal-in-defaults) in Defaults | The marker on the HUD that leads players to a cluster nobody has visited yet. |
| [`Signal`](#signal-in-theme) in Theme | The marker on the HUD that leads players to a cluster nobody has visited yet. |
| [`Slot`](#slot-in-theme) in Theme | Places something around the anchor. |
| [`Slot`](#slot-in-structure) in Structure | Places something around this structure, or inside it. |
| [`Slot`](#slot-in-entry) in Entry | Places something around this structure, or inside it. |
| [`Anchor`](#anchor) | The main grid in the middle of the cluster. |
| [`Scatter`](#scatter-in-slot) in Slot | Places each grid at a random spot around the parent, on the ground. |
| [`Scatter`](#scatter-in-slotprofile) in SlotProfile | Places each grid at a random spot around the parent, on the ground. |
| [`Pinned`](#pinned-in-slot) in Slot | Places one grid at a fixed spot in or on its parent. With OnGround, on the ground beside it. |
| [`Pinned`](#pinned-in-slotprofile) in SlotProfile | Places one grid at a fixed spot in or on its parent. With OnGround, on the ground beside it. |
| [`Line`](#line-in-slot) in Slot | A row of grids, such as a fence or a train. |
| [`Line`](#line-in-slotprofile) in SlotProfile | A row of grids, such as a fence or a train. |
| [`Line`](#line-in-anchor) in Anchor | A row of grids, such as a fence or a train. |
| [`Up`](#up-in-structure) in Structure | Which side of the prefab is its top, as a direction along the axes of its blocks. |
| [`Up`](#up-in-entry) in Entry | Which side of the prefab is its top, as a direction along the axes of its blocks. |
| [`Up`](#up-in-pinned) in Pinned | Which way the top of the grid points, seen from the parent. |
| [`Forward`](#forward-in-structure) in Structure | Which side of the prefab is its front, as a direction along the axes of its blocks. |
| [`Forward`](#forward-in-entry) in Entry | Which side of the prefab is its front, as a direction along the axes of its blocks. |
| [`Forward`](#forward-in-pinned) in Pinned | Which way the front of the grid points, seen from the parent. |
| [`Footprint`](#footprint-in-structure) in Structure | Your own box for the grid, instead of the box around all its blocks. Use it for a grid with a long overhang, such as a crane. |
| [`Footprint`](#footprint-in-entry) in Entry | Your own box for the grid, instead of the box around all its blocks. Use it for a grid with a long overhang, such as a crane. |
| [`Pivot`](#pivot-in-structure) in Structure | Moves the pivot, the point by which the grid is placed. |
| [`Pivot`](#pivot-in-entry) in Entry | Moves the pivot, the point by which the grid is placed. |
| [`Min`](#min) | The corner of the box with the smaller values: at the bottom left, in front. |
| [`Max`](#max) | The corner of the box with the larger values: at the top right, behind. |
| [`Offset`](#offset-in-pinned) in Pinned | The spot for the grid, measured from the pivot of the parent. |
| [`Offset`](#offset-in-line) in Line | A fixed spot for the first grid, measured from the pivot of the parent. |
| [`Conditions`](#conditions-in-defaults) in Defaults | The planets on which the themes of your mod can spawn. |
| [`Conditions`](#conditions-in-theme) in Theme | The planets on which it can spawn. |
| [`Conditions`](#conditions-in-entry) in Entry | The planets on which it can spawn. |
| [`Conditions`](#conditions-in-anchor) in Anchor | The planets on which it can spawn. |
| [`Conditions`](#conditions-in-slot) in Slot | The planets on which it can spawn. |
| [`Atmosphere`](#atmosphere) | Whether the planet needs an atmosphere. Required: it must have one. Forbidden: it must not have one. Any: both are fine. |
| [`Planets`](#planets) | The kinds of planet on which it can spawn, such as EarthLike or Mars. |
| [`Rule`](#rule) | Fills certain blocks with items from a container type. |
| [`Block`](#block) | A type of block that this rule fills. |
| [`Datapads`](#datapads) | Adds datapads to the loot of this rule. |
| [`Datapad`](#datapad) | One datapad of the set, with its title and text. |
| [`RemoveBlocks`](#removeblocks) | Removes blocks from the prefab. |
| [`ClearInventories`](#clearinventories) | Empties the inventories of blocks. |

## ScrapyardManifest

The first element of the file Scrapyard/Manifest.xml. This file makes your mod a content mod.

- **Keep in mind:** You can write content here or in the files you list. What is written here is read first, then the files in their order. The settings of a world can't be written here.
- **If left out:** Scrapyard uses nothing from your mod.
- **If it has a mistake:** If it is in SchemaVersion, Id or Defaults, nothing from your mod is used.
- **Can contain:** [`File`](#file), [`Defaults`](#defaults), [`StructureProfile`](#structureprofile), [`SlotProfile`](#slotprofile), [`Structure`](#structure), [`Pool`](#pool), [`Theme`](#theme), [`LootRules`](#lootrules), [`DatapadSet`](#datapadset), [`ProcessingRules`](#processingrules).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `SchemaVersion` | The version of this file format. | 1. | Required. |
| `Id` | The name of your mod. Other mods and admins use it to name your content. Don't change it later. If two mods have the same Id, only the first one is used. | letters without accents, digits, '\_' and '-'. | Required. |

```xml
<ScrapyardManifest SchemaVersion="1" Id="MyMod">
```

## ScrapyardContent

The first element of every file that the manifest lists.

- **If left out:** The file isn't used.
- **If it has a mistake:** The file isn't used.
- **Can contain:** [`StructureProfile`](#structureprofile), [`SlotProfile`](#slotprofile), [`Structure`](#structure), [`Pool`](#pool), [`Theme`](#theme), [`LootRules`](#lootrules), [`DatapadSet`](#datapadset), [`ProcessingRules`](#processingrules).

```xml
<ScrapyardContent xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xsi:noNamespaceSchemaLocation="https://scrapyard3.1f0.de/v1/Scrapyard.xsd">
```

## File

Names another file with content.

- **Goes into:** [`ScrapyardManifest`](#scrapyardmanifest). You can write it several times.
- **If left out:** Only what is written in the manifest is read.
- **If it has a mistake:** The file isn't used.
- **Its text:** The path of the file. It starts at the folder of your mod, such as Scrapyard/Farm.xml. Don't put the file into the Data folder. A file outside your mod isn't read. A file that you list twice is read once. It can't be empty.

```xml
<File>Scrapyard/Farm.xml</File>
```

## Defaults

Values for your whole mod. They are used wherever you write nothing else.

- **Goes into:** [`ScrapyardManifest`](#scrapyardmanifest).
- **If left out:** The built-in values are used, and each theme needs its own Owner.
- **If it has a mistake:** Nothing from your mod is used.
- **Can contain:** [`Signal`](#signal-in-defaults), [`Conditions`](#conditions-in-defaults).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Owner` | The tag of the faction that owns the clusters of your themes. Write it without spaces at the start or end. | a faction tag, such as SCRAP. | Each theme needs its own Owner. |
| `GroundOffset` | Sinks a building deeper into the ground, or lifts a vehicle or other dynamic grid above it. Measured from the highest ground below the grid. For a building, use a value below 0. A building always sinks by at least 0.5 m, so 0 to -0.5 changes nothing. For a dynamic grid, use a value above 0. | a number, in metres. | 0. |
| `MaxSlope` | The steepest ground the grid may stand on. 0 is flat ground. 90 allows any slope. | a number from 0 to 90, in degrees. | 25. |
| `MaxHeightVariation` | How uneven the ground below the grid may be: the difference in height between its lowest and its highest point. For a dynamic grid the slope itself doesn't count, only the bumps on it. | a number of 0 or more, in metres. | 3. |
| `Processing` | The ProcessingRules that change the prefab when it spawns. A profile or structure with its own Processing doesn't use these. `Processing=""` means none. If there are no ProcessingRules with one of the ids, structures that get it from here aren't used. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. If you write several, put commas between them. | None. |
| `Loot` | The LootRules for your themes, and for your structures when an admin places them alone. `Loot=""` means no loot. If there are no LootRules with this id, there is no loot either. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | No loot. |
| `Spacing` | How much space the grids of a slot keep to the other grids of the cluster. | a number of 0 or more, in metres. | 0. |

```xml
<Defaults Owner="SCRAP" Loot="BasicLoot" />
```

## StructureProfile

A named set of values that several structures can share.

- **Goes into:** [`ScrapyardManifest`](#scrapyardmanifest) or [`ScrapyardContent`](#scrapyardcontent). You can write it several times.
- **If left out:** Structures use their own values and those from Defaults.
- **If it has a mistake:** The profile isn't used, and neither is any structure that uses it.
- **Can contain:** [`Pose`](#pose-in-structureprofile).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Id` | The name by which you use it elsewhere. Two of the same kind in your mod can't have the same Id. If they do, neither is used. | a name without '/' or ',' and without spaces at the start or end. | Required. |
| `GroundOffset` | Sinks a building deeper into the ground, or lifts a vehicle or other dynamic grid above it. Measured from the highest ground below the grid. For a building, use a value below 0. A building always sinks by at least 0.5 m, so 0 to -0.5 changes nothing. For a dynamic grid, use a value above 0. | a number, in metres. | From Defaults, otherwise 0. |
| `MaxSlope` | The steepest ground the grid may stand on. 0 is flat ground. 90 allows any slope. | a number from 0 to 90, in degrees. | From Defaults, otherwise 25. |
| `MaxHeightVariation` | How uneven the ground below the grid may be: the difference in height between its lowest and its highest point. For a dynamic grid the slope itself doesn't count, only the bumps on it. | a number of 0 or more, in metres. | From Defaults, otherwise 3. |
| `Processing` | The ProcessingRules that change the prefab when it spawns. They replace the ones from Defaults. They aren't added to them. `Processing=""` means none. If there are no ProcessingRules with one of the ids, structures that get it from here aren't used. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. If you write several, put commas between them. | From Defaults, otherwise none. |
| `Loot` | The LootRules for the structures with this profile. `Loot=""` means no loot. If there are no LootRules with this id, there is no loot either. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | From the theme. If the structure is placed alone, from Defaults. |

```xml
<StructureProfile Id="Building" GroundOffset="-1.5" MaxSlope="8" MaxHeightVariation="2" Processing="Harmless" Loot="BasicLoot" />
```

## SlotProfile

A named set of values that several slots can share. It can also hold one placement: Scatter, Pinned or Line.

- **Goes into:** [`ScrapyardManifest`](#scrapyardmanifest) or [`ScrapyardContent`](#scrapyardcontent). You can write it several times.
- **If left out:** Slots use their own values.
- **If it has a mistake:** The profile isn't used, and neither is any slot that names it. The parent of such a slot isn't used either, unless the slot itself has `Required="false"`.
- **Contains one of:** [`Scatter`](#scatter-in-slotprofile), [`Pinned`](#pinned-in-slotprofile), [`Line`](#line-in-slotprofile).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Id` | The name by which you use it elsewhere. Two of the same kind in your mod can't have the same Id. If they do, neither is used. | a name without '/' or ',' and without spaces at the start or end. | Required. |
| `Count` | How many grids to place. A range such as 2-4 picks a random value from 2 to 4. With Pinned, more than 1 isn't possible. With 0 nothing spawns, and you get a warning. | a whole number or a range such as 3-4, without spaces. | 1. |
| `Chance` | The chance that the slot is used at all. It is rolled once, for all grids of the slot together. 0.5 means 50 %. With 0 nothing spawns, and you get a warning. | a number from 0 to 1. | 1. |
| `Spacing` | How much space the grids of this slot keep to the other grids of the cluster. Between two grids, the larger of their two values counts. If it is larger than the Distance, the grid never finds room. | a number of 0 or more, in metres. | From Defaults, otherwise 0. |
| `Required` | With true, the parent needs this slot: if no grid of the slot finds room, the parent isn't placed here either. One grid that finds room is enough. Slots that write Required themselves don't use this value. | true or false. | false. |
| `Poses` | Whether the grids of this slot use the poses of their structure. With false they always stand as built. This doesn't change the slots that these grids have themselves. | true or false. | true. |

```xml
<SlotProfile Id="NearAnchor" Count="1-2" Chance="0.7" Spacing="4" Required="true" Poses="false">
  <Scatter Distance="5-10" />
</SlotProfile>
```

## Structure

A building or vehicle, made from a prefab.

- **Goes into:** [`ScrapyardManifest`](#scrapyardmanifest) or [`ScrapyardContent`](#scrapyardcontent). You can write it several times.
- **If left out:** You can also write a structure directly in an Entry, with Prefab.
- **If it has a mistake:** The structure isn't used, and neither is anything that needs it.
- **Can contain:** [`Pose`](#pose-in-structure), [`Slot`](#slot-in-structure), [`Up`](#up-in-structure), [`Forward`](#forward-in-structure), [`Footprint`](#footprint-in-structure), [`Pivot`](#pivot-in-structure).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Prefab` | The name of the prefab. This is its SubtypeId in the prefab file, not the name of the file. | a prefab name. | Required. |
| `Id` | The name by which you use this structure elsewhere. Two of the same kind in your mod can't have the same Id. If they do, neither is used. A structure and a pool can't have the same Id either. | a name without '/' or ',' and without spaces at the start or end. | The name of the prefab. |
| `Profile` | The StructureProfile that this structure takes values from. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | None. |
| `ForceStatic` | With true, the base of a building becomes static, for a prefab that wasn't saved as a station. The prefab needs exactly one large grid that holds all others by rotors, hinges, pistons or wheels. | true or false. | false. |
| `Yaw` | Corrects which side is the front, if Scrapyard picks the wrong one. 180 turns a vehicle around that faces backwards. Angles count clockwise, seen from above: 90 says that the front is on the right side of what Scrapyard has found. Scrapyard finds the front by a cockpit, a Remote Control, a seat, a bed or an AI flight block, otherwise by the grid itself. Not allowed together with Up and Forward. | a number from -360 to 360, in degrees. | The front stays as Scrapyard finds it, or as Up and Forward set it. |
| `GroundOffset` | Sinks a building deeper into the ground, or lifts a vehicle or other dynamic grid above it. Measured from the highest ground below the grid. For a building, use a value below 0. A building always sinks by at least 0.5 m, so 0 to -0.5 changes nothing. For a dynamic grid, use a value above 0. | a number, in metres. | From its Profile, otherwise from Defaults, otherwise 0. |
| `MaxSlope` | The steepest ground the grid may stand on. 0 is flat ground. 90 allows any slope. | a number from 0 to 90, in degrees. | From its Profile, otherwise from Defaults, otherwise 25. |
| `MaxHeightVariation` | How uneven the ground below the grid may be: the difference in height between its lowest and its highest point. For a dynamic grid the slope itself doesn't count, only the bumps on it. | a number of 0 or more, in metres. | From its Profile, otherwise from Defaults, otherwise 3. |
| `Processing` | The ProcessingRules that change the prefab when it spawns. They replace the ones from the Profile and from Defaults. They aren't added to them. `Processing=""` means none. If there are no ProcessingRules with one of the ids, the structure isn't used. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. If you write several, put commas between them. | From its Profile, otherwise from Defaults, otherwise none. |
| `Loot` | The LootRules for this structure. `Loot=""` means no loot. If there are no LootRules with this id, there is no loot either. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | From its Profile, otherwise from the theme. If the structure is placed alone, from Defaults. |

```xml
<Structure Prefab="My Silo" MaxSlope="8" MaxHeightVariation="2" />
```

## Pool

A list of things that can spawn. One of its entries is picked at random.

- **Goes into:** [`ScrapyardManifest`](#scrapyardmanifest) or [`ScrapyardContent`](#scrapyardcontent). You can write it several times.
- **If left out:** A slot can also name a structure, or have its own Entry elements.
- **If it has a mistake:** The pool isn't used. With `Mode="Extend"`, only what you add isn't used.
- **Can contain:** [`Entry`](#entry-in-pool).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Id` | The name by which you use it elsewhere. Two of the same kind in your mod can't have the same Id. If they do, neither is used. A structure and a pool can't have the same Id either. Only with `Mode="Extend"` it has a slash: then write the id of the pool you add to, such as OtherMod/Sheds. | a name without '/' or ',' and without spaces at the start or end. | Required. |
| `Mode` | Write Extend to add entries to a pool that already exists, usually one from another mod. You can only add. You can't change what is already there. **If it has a mistake:** What you add isn't used. The pool you add to stays as it is. | Extend. | This is a new pool. |
| `Profile` | The StructureProfile for all entries with Prefab that don't name one themselves. Entries with Ref don't use it. **If it has a mistake:** If this isn't a valid id, the pool isn't used, and neither are these structures. If there is no profile with this id, only these structures aren't used. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | None. |
| `NothingWeight` | How often the pool gives nothing, compared with the Weight of its entries. Not allowed together with `Mode="Extend"`. An anchor must always spawn a grid. So its pool can't have a NothingWeight, and neither can a pool inside that pool. Otherwise the theme isn't used. If an entry that another mod added is the reason, only that entry isn't used. An anchor with a Line may use such a pool: its first grid always spawns, and the later ones can leave gaps. | a number of 0 or more. | 0. |

```xml
<Pool Id="Sheds">
  <Entry Prefab="Shed Long" />
  <Entry Prefab="Shed Short" />
</Pool>
```

## Theme

A whole cluster: an anchor in the middle, and slots around it.

- **Goes into:** [`ScrapyardManifest`](#scrapyardmanifest) or [`ScrapyardContent`](#scrapyardcontent). You can write it several times.
- **If left out:** There is no such cluster to spawn.
- **If it has a mistake:** The theme isn't used. With `Mode="Extend"`, only what you add isn't used.
- **Can contain:** [`Signal`](#signal-in-theme), [`Slot`](#slot-in-theme), [`Anchor`](#anchor), [`Conditions`](#conditions-in-theme).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Id` | The name by which you use it elsewhere. Two of the same kind in your mod can't have the same Id. If they do, neither is used. Only with `Mode="Extend"` it has a slash: then write the id of the theme you add to, such as OtherMod/Farm. | a name without '/' or ',' and without spaces at the start or end. | Required. |
| `Mode` | Write Extend to add slots to a theme that already exists, usually one from another mod. You can only add. You can't change what is already there. **If it has a mistake:** What you add isn't used. The theme you add to stays as it is. | Extend. | This is a new theme. |
| `Owner` | The tag of the faction that owns the clusters of this theme. Not allowed together with `Mode="Extend"`. Write it without spaces at the start or end. | a faction tag, such as SCRAP. | From Defaults. If there is none either, the theme isn't used. |
| `Weight` | How often the theme spawns, compared with all other themes that fit the planet, from all mods. Not allowed together with `Mode="Extend"`. With 0 it is never picked, and you get a warning. | a number of 0 or more. | 1. |
| `Loot` | The LootRules for all structures that don't name any themselves. Not allowed together with `Mode="Extend"`. `Loot=""` means no loot. If there are no LootRules with this id, there is no loot either. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | From Defaults, otherwise no loot. |

```xml
<Theme Id="Farm" Weight="2">
  <Anchor Ref="My Silo" />
  <Slot Ref="Sheds" Count="1-3">
    <Scatter Distance="15-30" />
  </Slot>
</Theme>
```

## LootRules

A named set of rules that fill containers with loot.

- **Goes into:** [`ScrapyardManifest`](#scrapyardmanifest) or [`ScrapyardContent`](#scrapyardcontent). You can write it several times.
- **If left out:** Your mod has no loot rules of its own.
- **If it has a mistake:** The set isn't used. Themes and structures that name it still spawn, but get no loot from it.
- **Can contain:** [`Rule`](#rule).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Id` | The name by which you use it elsewhere. Two of the same kind in your mod can't have the same Id. If they do, neither is used. | a name without '/' or ',' and without spaces at the start or end. | Required. |

```xml
<LootRules Id="BasicLoot">
  <Rule Container="MyCargoLoot" Count="0-6">
    <Block Type="CargoContainer" Subtype="LargeBlockSmallContainer" />
  </Rule>
  <Rule Container="MyLockerLoot" Fraction="0.5">
    <Block Type="CargoContainer" Subtype="LargeBlockLockers" />
    <Datapads From="SettlerStories" Chance="0.2" Count="1" />
  </Rule>
</LootRules>
```

## DatapadSet

A named set of texts for datapads, which players can find as loot.

- **Goes into:** [`ScrapyardManifest`](#scrapyardmanifest) or [`ScrapyardContent`](#scrapyardcontent). You can write it several times.
- **If left out:** Your mod has no datapads of its own.
- **If it has a mistake:** The set isn't used. Loot rules that name it still give their other loot.
- **Can contain:** [`Datapad`](#datapad).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Id` | The name by which you use it elsewhere. Two of the same kind in your mod can't have the same Id. If they do, neither is used. | a name without '/' or ',' and without spaces at the start or end. | Required. |

```xml
<DatapadSet Id="SettlerStories">
  <Datapad Title="Day 41" Weight="2">We have water for six days. After that we walk to the depot.</Datapad>
</DatapadSet>
```

## ProcessingRules

A named set of rules that change a prefab when it spawns.

- **Goes into:** [`ScrapyardManifest`](#scrapyardmanifest) or [`ScrapyardContent`](#scrapyardcontent). You can write it several times.
- **If left out:** Your mod has no such rules of its own.
- **If it has a mistake:** The whole set isn't used, and neither is any structure that uses it, also through its Profile or Defaults.
- **Can contain:** [`RemoveBlocks`](#removeblocks), [`ClearInventories`](#clearinventories).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Id` | The name by which you use it elsewhere. Two of the same kind in your mod can't have the same Id. If they do, neither is used. | a name without '/' or ',' and without spaces at the start or end. | Required. |

```xml
<ProcessingRules Id="Harmless">
  <RemoveBlocks Type="Warhead" />
  <ClearInventories Type="CargoContainer" />
</ProcessingRules>
```

## Pose

### Pose in StructureProfile

One way the grid can lie, such as on its side. If you write several, each grid picks one at random.

- **Goes into:** [`StructureProfile`](#structureprofile). You can write it several times.
- **Keep in mind:** Angles count from how the grid stands without a pose. The poses of a structure replace all poses of its profile. A Pose without attributes is the grid as built. If a pose turns the grid, the structure can't have a Footprint, a Pivot, a slot with Pinned, or a slot with a Line that has an Offset.
- **If left out:** Structures stand as built, or use their own poses.
- **If it has a mistake:** The profile isn't used, and neither is any structure that uses it.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Roll` | Tips the grid over to its right. 90 lays it on its right side, 180 on its roof. The grid is turned by Roll first, then by Pitch, then by Yaw. | a number from -360 to 360, in degrees. | 0. |
| `Pitch` | Lifts the front of the grid. 90 stands it on its tail. The grid is turned by Roll first, then by Pitch, then by Yaw. | a number from -360 to 360, in degrees. | 0. |
| `Yaw` | Turns the grid clockwise, seen from above. 90 is a quarter turn to the right. The grid is turned by Roll first, then by Pitch, then by Yaw. The Yaw of a structure works the other way round, as it says where the front is. | a number from -360 to 360, in degrees. | 0. |
| `Weight` | How often this pose is picked, compared with the other poses. It doesn't change how often the grid itself spawns. With 0 it is never picked, and you get a warning. At least one pose needs a Weight above 0. | a number of 0 or more. | 1. |

```xml
<Pose Roll="90" />
```

### Pose in Structure

One way the grid can lie, such as on its side. If you write several, each grid picks one at random.

- **Goes into:** [`Structure`](#structure). You can write it several times.
- **Keep in mind:** Angles count from how the grid stands without a pose. The poses of a structure replace all poses of its profile. A Pose without attributes is the grid as built. If a pose turns the grid, the structure can't have a Footprint, a Pivot, a slot with Pinned, or a slot with a Line that has an Offset.
- **If left out:** From its Profile, otherwise the grid stands as built.
- **If it has a mistake:** The structure isn't used, and neither is anything that needs it.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Roll` | Tips the grid over to its right. 90 lays it on its right side, 180 on its roof. The grid is turned by Roll first, then by Pitch, then by Yaw. | a number from -360 to 360, in degrees. | 0. |
| `Pitch` | Lifts the front of the grid. 90 stands it on its tail. The grid is turned by Roll first, then by Pitch, then by Yaw. | a number from -360 to 360, in degrees. | 0. |
| `Yaw` | Turns the grid clockwise, seen from above. 90 is a quarter turn to the right. The grid is turned by Roll first, then by Pitch, then by Yaw. The Yaw of a structure works the other way round, as it says where the front is. | a number from -360 to 360, in degrees. | 0. |
| `Weight` | How often this pose is picked, compared with the other poses. It doesn't change how often the grid itself spawns. With 0 it is never picked, and you get a warning. At least one pose needs a Weight above 0. | a number of 0 or more. | 1. |

```xml
<Pose Roll="90" />
```

### Pose in Entry

One way the grid can lie, such as on its side. If you write several, each grid picks one at random.

- **Goes into:** [`Entry`](#entry). You can write it several times.
- **Keep in mind:** Angles count from how the grid stands without a pose. The poses of a structure replace all poses of its profile. A Pose without attributes is the grid as built. If a pose turns the grid, the structure can't have a Footprint, a Pivot, a slot with Pinned, or a slot with a Line that has an Offset. Only together with Prefab. An entry with Ref that has this isn't used.
- **If left out:** From its Profile, otherwise the grid stands as built.
- **If it has a mistake:** The structure isn't used, and neither is anything that needs it.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Roll` | Tips the grid over to its right. 90 lays it on its right side, 180 on its roof. The grid is turned by Roll first, then by Pitch, then by Yaw. | a number from -360 to 360, in degrees. | 0. |
| `Pitch` | Lifts the front of the grid. 90 stands it on its tail. The grid is turned by Roll first, then by Pitch, then by Yaw. | a number from -360 to 360, in degrees. | 0. |
| `Yaw` | Turns the grid clockwise, seen from above. 90 is a quarter turn to the right. The grid is turned by Roll first, then by Pitch, then by Yaw. The Yaw of a structure works the other way round, as it says where the front is. | a number from -360 to 360, in degrees. | 0. |
| `Weight` | How often this pose is picked, compared with the other poses. It doesn't change how often the grid itself spawns. With 0 it is never picked, and you get a warning. At least one pose needs a Weight above 0. | a number of 0 or more. | 1. |

```xml
<Pose Roll="90" />
```

## Entry

### Entry in Pool

One of the things that can spawn. If there are several entries, one is picked at random for each grid.

- **Goes into:** [`Pool`](#pool). You can write it several times.
- **Keep in mind:** Needs either Ref or Prefab. Ref names a structure or pool that is written elsewhere. Prefab makes a new structure right here, with everything a Structure can have.
- **If left out:** The pool isn't used, as it needs at least one entry of its own with a Weight above 0. With `Mode="Extend"` you only get a warning.
- **If it has a mistake:** The entry isn't used. If the mistake is in the settings of its structure, the structure can't be used elsewhere either.
- **Can contain:** [`Pose`](#pose-in-entry), [`Slot`](#slot-in-entry), [`Up`](#up-in-entry), [`Forward`](#forward-in-entry), [`Footprint`](#footprint-in-entry), [`Pivot`](#pivot-in-entry), [`Conditions`](#conditions-in-entry).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Prefab` | The name of the prefab. This is its SubtypeId in the prefab file, not the name of the file. | a prefab name. | Use Ref instead. |
| `Id` | The name by which you use this structure elsewhere. Two of the same kind in your mod can't have the same Id. If they do, neither is used. A structure and a pool can't have the same Id either. Only together with Prefab. An entry with Ref that has this isn't used. | a name without '/' or ',' and without spaces at the start or end. | The name of the prefab. |
| `Profile` | The StructureProfile that this structure takes values from. Only together with Prefab. An entry with Ref that has this isn't used. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | The Profile of the pool, otherwise none. |
| `ForceStatic` | With true, the base of a building becomes static, for a prefab that wasn't saved as a station. The prefab needs exactly one large grid that holds all others by rotors, hinges, pistons or wheels. Only together with Prefab. An entry with Ref that has this isn't used. | true or false. | false. |
| `Yaw` | Corrects which side is the front, if Scrapyard picks the wrong one. 180 turns a vehicle around that faces backwards. Angles count clockwise, seen from above: 90 says that the front is on the right side of what Scrapyard has found. Scrapyard finds the front by a cockpit, a Remote Control, a seat, a bed or an AI flight block, otherwise by the grid itself. Not allowed together with Up and Forward. Only together with Prefab. An entry with Ref that has this isn't used. | a number from -360 to 360, in degrees. | The front stays as Scrapyard finds it, or as Up and Forward set it. |
| `GroundOffset` | Sinks a building deeper into the ground, or lifts a vehicle or other dynamic grid above it. Measured from the highest ground below the grid. For a building, use a value below 0. A building always sinks by at least 0.5 m, so 0 to -0.5 changes nothing. For a dynamic grid, use a value above 0. Only together with Prefab. An entry with Ref that has this isn't used. | a number, in metres. | From its Profile, otherwise from Defaults, otherwise 0. |
| `MaxSlope` | The steepest ground the grid may stand on. 0 is flat ground. 90 allows any slope. Only together with Prefab. An entry with Ref that has this isn't used. | a number from 0 to 90, in degrees. | From its Profile, otherwise from Defaults, otherwise 25. |
| `MaxHeightVariation` | How uneven the ground below the grid may be: the difference in height between its lowest and its highest point. For a dynamic grid the slope itself doesn't count, only the bumps on it. Only together with Prefab. An entry with Ref that has this isn't used. | a number of 0 or more, in metres. | From its Profile, otherwise from Defaults, otherwise 3. |
| `Processing` | The ProcessingRules that change the prefab when it spawns. They replace the ones from the Profile and from Defaults. They aren't added to them. `Processing=""` means none. If there are no ProcessingRules with one of the ids, the structure isn't used. Only together with Prefab. An entry with Ref that has this isn't used. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. If you write several, put commas between them. | From its Profile, otherwise from Defaults, otherwise none. |
| `Loot` | The LootRules for this structure. `Loot=""` means no loot. If there are no LootRules with this id, there is no loot either. Only together with Prefab. An entry with Ref that has this isn't used. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | From its Profile, otherwise from the theme. If the structure is placed alone, from Defaults. |
| `Ref` | The id of a structure or pool. A pool can't contain itself, not even through another pool. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | Use Prefab instead. |
| `Weight` | How often this entry is picked, compared with the other entries. With 0 it is never picked, and you get a warning. | a number of 0 or more. | 1 for a structure. For a pool, the Weight of all its entries together, plus its NothingWeight. Where a grid must spawn, the NothingWeight isn't added. |

```xml
<Entry Prefab="Shed Long" />
```

### Entry in Slot and Anchor

One of the things that can spawn. If there are several entries, one is picked at random for each grid.

- **Goes into:** [`Slot`](#slot) or [`Anchor`](#anchor). You can write it several times.
- **Keep in mind:** Needs either Ref or Prefab. Ref names a structure or pool that is written elsewhere. Prefab makes a new structure right here, with everything a Structure can have.
- **If left out:** Use Ref instead.
- **If it has a mistake:** The entry isn't used. If the mistake is in the settings of its structure, the structure can't be used elsewhere either.
- **Can contain:** [`Pose`](#pose-in-entry), [`Slot`](#slot-in-entry), [`Up`](#up-in-entry), [`Forward`](#forward-in-entry), [`Footprint`](#footprint-in-entry), [`Pivot`](#pivot-in-entry), [`Conditions`](#conditions-in-entry).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Prefab` | The name of the prefab. This is its SubtypeId in the prefab file, not the name of the file. | a prefab name. | Use Ref instead. |
| `Id` | The name by which you use this structure elsewhere. Two of the same kind in your mod can't have the same Id. If they do, neither is used. A structure and a pool can't have the same Id either. Only together with Prefab. An entry with Ref that has this isn't used. | a name without '/' or ',' and without spaces at the start or end. | The name of the prefab. |
| `Profile` | The StructureProfile that this structure takes values from. Only together with Prefab. An entry with Ref that has this isn't used. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | None. |
| `ForceStatic` | With true, the base of a building becomes static, for a prefab that wasn't saved as a station. The prefab needs exactly one large grid that holds all others by rotors, hinges, pistons or wheels. Only together with Prefab. An entry with Ref that has this isn't used. | true or false. | false. |
| `Yaw` | Corrects which side is the front, if Scrapyard picks the wrong one. 180 turns a vehicle around that faces backwards. Angles count clockwise, seen from above: 90 says that the front is on the right side of what Scrapyard has found. Scrapyard finds the front by a cockpit, a Remote Control, a seat, a bed or an AI flight block, otherwise by the grid itself. Not allowed together with Up and Forward. Only together with Prefab. An entry with Ref that has this isn't used. | a number from -360 to 360, in degrees. | The front stays as Scrapyard finds it, or as Up and Forward set it. |
| `GroundOffset` | Sinks a building deeper into the ground, or lifts a vehicle or other dynamic grid above it. Measured from the highest ground below the grid. For a building, use a value below 0. A building always sinks by at least 0.5 m, so 0 to -0.5 changes nothing. For a dynamic grid, use a value above 0. Only together with Prefab. An entry with Ref that has this isn't used. | a number, in metres. | From its Profile, otherwise from Defaults, otherwise 0. |
| `MaxSlope` | The steepest ground the grid may stand on. 0 is flat ground. 90 allows any slope. Only together with Prefab. An entry with Ref that has this isn't used. | a number from 0 to 90, in degrees. | From its Profile, otherwise from Defaults, otherwise 25. |
| `MaxHeightVariation` | How uneven the ground below the grid may be: the difference in height between its lowest and its highest point. For a dynamic grid the slope itself doesn't count, only the bumps on it. Only together with Prefab. An entry with Ref that has this isn't used. | a number of 0 or more, in metres. | From its Profile, otherwise from Defaults, otherwise 3. |
| `Processing` | The ProcessingRules that change the prefab when it spawns. They replace the ones from the Profile and from Defaults. They aren't added to them. `Processing=""` means none. If there are no ProcessingRules with one of the ids, the structure isn't used. Only together with Prefab. An entry with Ref that has this isn't used. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. If you write several, put commas between them. | From its Profile, otherwise from Defaults, otherwise none. |
| `Loot` | The LootRules for this structure. `Loot=""` means no loot. If there are no LootRules with this id, there is no loot either. Only together with Prefab. An entry with Ref that has this isn't used. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | From its Profile, otherwise from the theme. If the structure is placed alone, from Defaults. |
| `Ref` | The id of a structure or pool. A pool can't contain itself, not even through another pool. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | Use Prefab instead. |
| `Weight` | How often this entry is picked, compared with the other entries. With 0 it is never picked, and you get a warning. | a number of 0 or more. | 1 for a structure. For a pool, the Weight of all its entries together, plus its NothingWeight. Where a grid must spawn, the NothingWeight isn't added. |

```xml
<Entry Ref="Cars" />
```

## Signal

### Signal in Defaults

The marker on the HUD that leads players to a cluster nobody has visited yet.

- **Goes into:** [`Defaults`](#defaults).
- **Keep in mind:** Markers only show if the admin has turned them on.
- **If left out:** The built-in marker.
- **If it has a mistake:** The built-in value is used instead, and you get a warning. If you write two Signal elements, neither is used.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Enabled` | Whether the clusters of your themes have a marker. | true or false. | true. |
| `Label` | The name a player sees when looking near the marker. A plain letter counts as one byte, a letter such as é or ü as two. | one line of text without tabs or invisible characters, at most 64 bytes. | Salvage. |
| `Colour` | The colour of the marker. | # and six digits from 0-9 and A-F, two each for red, green and blue. | #FFC341. |

```xml
<Signal Enabled="true" Label="Old yard" Colour="#C98B4A" />
```

### Signal in Theme

The marker on the HUD that leads players to a cluster nobody has visited yet.

- **Goes into:** [`Theme`](#theme).
- **Keep in mind:** Markers only show if the admin has turned them on. Not allowed together with `Mode="Extend"`.
- **If left out:** From Defaults, otherwise the built-in marker.
- **If it has a mistake:** The value from Defaults or the built-in value is used instead, and you get a warning. If you write two Signal elements, neither is used.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Enabled` | Whether the clusters of this theme have a marker. | true or false. | From Signal in Defaults, otherwise true. |
| `Label` | The name a player sees when looking near the marker. A plain letter counts as one byte, a letter such as é or ü as two. | one line of text without tabs or invisible characters, at most 64 bytes. | From Signal in Defaults, otherwise Salvage. |
| `Colour` | The colour of the marker. | # and six digits from 0-9 and A-F, two each for red, green and blue. | From Signal in Defaults, otherwise #FFC341. |

```xml
<Signal Enabled="true" Label="Old yard" Colour="#C98B4A" />
```

## Slot

### Slot in Theme

Places something around the anchor.

- **Goes into:** [`Theme`](#theme). You can write it several times.
- **Keep in mind:** A slot needs to know what to place: write a Ref or Entry elements. It also needs to know where: write one of Scatter, Pinned and Line, here or in its SlotProfile.
- **If left out:** Nothing else is placed there.
- **If it has a mistake:** The slot isn't used. If it is a required slot, its parent isn't used either, and that can go up to the whole theme. If you add slots to another mod's theme and a required one has a mistake, none of them are used.
- **Can contain:** [`Entry`](#entry-in-slot-and-anchor), [`Scatter`](#scatter-in-slot), [`Pinned`](#pinned-in-slot), [`Line`](#line-in-slot), [`Conditions`](#conditions-in-slot).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Ref` | The id of the structure or pool to place. Not allowed together with Entry elements. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | Use Entry elements instead. |
| `Profile` | The SlotProfile that it takes values from. If there is no profile with this id, the slot isn't used, and neither is its parent, unless the slot itself has `Required="false"`. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | None. |
| `Count` | How many grids to place. A range such as 2-4 picks a random value from 2 to 4. With Pinned, more than 1 isn't possible. With 0 nothing spawns, and you get a warning. | a whole number or a range such as 3-4, without spaces. | From its SlotProfile, otherwise 1. |
| `Chance` | The chance that the slot is used at all. It is rolled once, for all grids of the slot together. 0.5 means 50 %. With 0 nothing spawns, and you get a warning. | a number from 0 to 1. | From its SlotProfile, otherwise 1. |
| `Spacing` | How much space the grids of this slot keep to the other grids of the cluster. Between two grids, the larger of their two values counts. If it is larger than the Distance, the grid never finds room. | a number of 0 or more, in metres. | From its SlotProfile, otherwise from Defaults, otherwise 0. |
| `Required` | With true, the parent needs this slot: if no grid of the slot finds room, the parent isn't placed here either. One grid that finds room is enough. If the value has a mistake, it counts as true. | true or false. | From its SlotProfile, otherwise false. |
| `Poses` | Whether the grids of this slot use the poses of their structure. With false they always stand as built. This doesn't change the slots that these grids have themselves. | true or false. | From its SlotProfile, otherwise true. |

```xml
<Slot Ref="Sheds" Count="1-3">
  <Scatter Distance="15-30" />
</Slot>
```

### Slot in Structure

Places something around this structure, or inside it.

- **Goes into:** [`Structure`](#structure). You can write it several times.
- **Keep in mind:** A slot needs to know what to place: write a Ref or Entry elements. It also needs to know where: write one of Scatter, Pinned and Line, here or in its SlotProfile.
- **If left out:** Nothing else is placed there.
- **If it has a mistake:** The slot isn't used. If it is a required slot, its parent isn't used either, and that can go up to the whole theme. If you add slots to another mod's theme and a required one has a mistake, none of them are used.
- **Can contain:** [`Entry`](#entry-in-slot-and-anchor), [`Scatter`](#scatter-in-slot), [`Pinned`](#pinned-in-slot), [`Line`](#line-in-slot), [`Conditions`](#conditions-in-slot).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Ref` | The id of the structure or pool to place. Not allowed together with Entry elements. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | Use Entry elements instead. |
| `Profile` | The SlotProfile that it takes values from. If there is no profile with this id, the slot isn't used, and neither is its parent, unless the slot itself has `Required="false"`. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | None. |
| `Count` | How many grids to place. A range such as 2-4 picks a random value from 2 to 4. With Pinned, more than 1 isn't possible. With 0 nothing spawns, and you get a warning. | a whole number or a range such as 3-4, without spaces. | From its SlotProfile, otherwise 1. |
| `Chance` | The chance that the slot is used at all. It is rolled once, for all grids of the slot together. 0.5 means 50 %. With 0 nothing spawns, and you get a warning. | a number from 0 to 1. | From its SlotProfile, otherwise 1. |
| `Spacing` | How much space the grids of this slot keep to the other grids of the cluster. Between two grids, the larger of their two values counts. If it is larger than the Distance, the grid never finds room. | a number of 0 or more, in metres. | From its SlotProfile, otherwise from Defaults, otherwise 0. |
| `Required` | With true, the parent needs this slot: if no grid of the slot finds room, the parent isn't placed here either. One grid that finds room is enough. If the value has a mistake, it counts as true. | true or false. | From its SlotProfile, otherwise false. |
| `Poses` | Whether the grids of this slot use the poses of their structure. With false they always stand as built. This doesn't change the slots that these grids have themselves. | true or false. | From its SlotProfile, otherwise true. |

```xml
<Slot Ref="Cars">
  <Pinned Yaw="0 180">
    <Offset x="0" y="2.5" z="5" />
  </Pinned>
</Slot>
```

### Slot in Entry

Places something around this structure, or inside it.

- **Goes into:** [`Entry`](#entry). You can write it several times.
- **Keep in mind:** A slot needs to know what to place: write a Ref or Entry elements. It also needs to know where: write one of Scatter, Pinned and Line, here or in its SlotProfile. Only together with Prefab. An entry with Ref that has this isn't used.
- **If left out:** Nothing else is placed there.
- **If it has a mistake:** The slot isn't used. If it is a required slot, its parent isn't used either, and that can go up to the whole theme. If you add slots to another mod's theme and a required one has a mistake, none of them are used.
- **Can contain:** [`Entry`](#entry-in-slot-and-anchor), [`Scatter`](#scatter-in-slot), [`Pinned`](#pinned-in-slot), [`Line`](#line-in-slot), [`Conditions`](#conditions-in-slot).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Ref` | The id of the structure or pool to place. Not allowed together with Entry elements. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | Use Entry elements instead. |
| `Profile` | The SlotProfile that it takes values from. If there is no profile with this id, the slot isn't used, and neither is its parent, unless the slot itself has `Required="false"`. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | None. |
| `Count` | How many grids to place. A range such as 2-4 picks a random value from 2 to 4. With Pinned, more than 1 isn't possible. With 0 nothing spawns, and you get a warning. | a whole number or a range such as 3-4, without spaces. | From its SlotProfile, otherwise 1. |
| `Chance` | The chance that the slot is used at all. It is rolled once, for all grids of the slot together. 0.5 means 50 %. With 0 nothing spawns, and you get a warning. | a number from 0 to 1. | From its SlotProfile, otherwise 1. |
| `Spacing` | How much space the grids of this slot keep to the other grids of the cluster. Between two grids, the larger of their two values counts. If it is larger than the Distance, the grid never finds room. | a number of 0 or more, in metres. | From its SlotProfile, otherwise from Defaults, otherwise 0. |
| `Required` | With true, the parent needs this slot: if no grid of the slot finds room, the parent isn't placed here either. One grid that finds room is enough. If the value has a mistake, it counts as true. | true or false. | From its SlotProfile, otherwise false. |
| `Poses` | Whether the grids of this slot use the poses of their structure. With false they always stand as built. This doesn't change the slots that these grids have themselves. | true or false. | From its SlotProfile, otherwise true. |

```xml
<Slot Ref="Sheds" Profile="NearAnchor" Count="1-2" Chance="0.7" Spacing="4" Required="true" Poses="false" />
```

## Anchor

The main grid in the middle of the cluster.

- **Goes into:** [`Theme`](#theme).
- **Keep in mind:** Needs a Ref or Entry elements. It can have a Line, but no Scatter or Pinned. An anchor must always spawn a grid. So its pool can't have a NothingWeight, and neither can a pool inside that pool. Otherwise the theme isn't used. If an entry that another mod added is the reason, only that entry isn't used. An anchor with a Line may use such a pool: its first grid always spawns, and the later ones can leave gaps.
- **If left out:** The theme isn't used. With `Mode="Extend"` there can't be an Anchor.
- **If it has a mistake:** The theme isn't used.
- **Can contain:** [`Entry`](#entry-in-slot-and-anchor), [`Line`](#line-in-anchor), [`Conditions`](#conditions-in-anchor).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Ref` | The id of the structure or pool to place. Not allowed together with Entry elements. An anchor must always spawn a grid. So its pool can't have a NothingWeight, and neither can a pool inside that pool. Otherwise the theme isn't used. If an entry that another mod added is the reason, only that entry isn't used. An anchor with a Line may use such a pool: its first grid always spawns, and the later ones can leave gaps. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | Use Entry elements instead. |
| `Profile` | The SlotProfile that it takes values from. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | None. |
| `Count` | How many grids to place. A range such as 2-4 picks a random value from 2 to 4. More than 1 needs a Line. | a whole number or a range such as 3-4, without spaces. At least 1, also when it comes from the SlotProfile. | From its SlotProfile, otherwise 1. |
| `Chance` | The chance that the slot is used at all. It is rolled once, for all grids of the slot together. An anchor always spawns, so only 1 is possible. | a number from 0 to 1. At least 1, also when it comes from the SlotProfile. | From its SlotProfile, otherwise 1. |
| `Spacing` | How much space the grids of this slot keep to the other grids of the cluster. Between two grids, the larger of their two values counts. If it is larger than the Distance, the grid never finds room. | a number of 0 or more, in metres. | From its SlotProfile, otherwise from Defaults, otherwise 0. |
| `Required` | **Ignored here.** Not needed, as an anchor is always required. You get a warning. | true or false. | Nothing changes. |
| `Poses` | Whether the grids of this slot use the poses of their structure. With false they always stand as built. Use false if a slot of the theme is pinned to the anchor and only fits the anchor as built. | true or false. | From its SlotProfile, otherwise true. |

```xml
<Anchor Ref="My Silo" />
```

## Scatter

### Scatter in Slot

Places each grid at a random spot around the parent, on the ground.

- **Goes into:** [`Slot`](#slot).
- **Keep in mind:** Write only one of Scatter, Pinned and Line. It replaces the whole placement from the SlotProfile.
- **If left out:** Use another placement, or the one from its SlotProfile.
- **If it has a mistake:** The slot isn't used. If it is a required slot, its parent isn't used either, and that can go up to the whole theme. If you add slots to another mod's theme and a required one has a mistake, none of them are used.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Distance` | How far away from the parent. Measured from the edge of one grid's box to the edge of the other's, seen from above. A range such as 2-4 picks a random value from 2 to 4. More than 10000 m gives a warning. | a number or a range such as 5-10, without spaces, in metres. | Required. |
| `Yaw` | Which way the grid faces. 0 is the way the parent faces, 90 is a quarter turn to the right of that. With FaceParent, 0 is straight at the parent and 180 is away from it. With several numbers, each grid picks one at random. Write a number twice to make it twice as likely. | one or more numbers from -360 to 360, with spaces between them, in degrees. | A random direction. With FaceParent, straight at the parent. |
| `FaceParent` | With true, the front of the grid points at the parent. A Yaw then turns it further from there. | true or false. | false. |

```xml
<Scatter Distance="15-30" />
```

### Scatter in SlotProfile

Places each grid at a random spot around the parent, on the ground.

- **Goes into:** [`SlotProfile`](#slotprofile).
- **Keep in mind:** Write only one of Scatter, Pinned and Line.
- **If left out:** The profile has no such placement.
- **If it has a mistake:** The profile isn't used, and neither is any slot that names it. The parent of such a slot isn't used either, unless the slot itself has `Required="false"`.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Distance` | How far away from the parent. Measured from the edge of one grid's box to the edge of the other's, seen from above. A range such as 2-4 picks a random value from 2 to 4. More than 10000 m gives a warning. | a number or a range such as 5-10, without spaces, in metres. | Required. |
| `Yaw` | Which way the grid faces. 0 is the way the parent faces, 90 is a quarter turn to the right of that. With FaceParent, 0 is straight at the parent and 180 is away from it. With several numbers, each grid picks one at random. Write a number twice to make it twice as likely. | one or more numbers from -360 to 360, with spaces between them, in degrees. | A random direction. With FaceParent, straight at the parent. |
| `FaceParent` | With true, the front of the grid points at the parent. A Yaw then turns it further from there. | true or false. | false. |

```xml
<Scatter Distance="5-10" />
```

## Pinned

### Pinned in Slot

Places one grid at a fixed spot in or on its parent. With OnGround, on the ground beside it.

- **Goes into:** [`Slot`](#slot).
- **Keep in mind:** Without `OnGround="true"` it is only for dynamic grids, such as vehicles: no prefab that the slot can pick may have a static grid. Write only one of Scatter, Pinned and Line. It replaces the whole placement from the SlotProfile.
- **If left out:** Use another placement, or the one from its SlotProfile.
- **If it has a mistake:** The slot isn't used. If it is a required slot, its parent isn't used either, and that can go up to the whole theme. If you add slots to another mod's theme and a required one has a mistake, none of them are used.
- **Can contain:** [`Up`](#up-in-pinned), [`Forward`](#forward-in-pinned), [`Offset`](#offset-in-pinned).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `OnGround` | With true, the grid stands on the ground at this spot beside the parent. Buildings need this. | true or false. | false. |
| `Yaw` | Which way the grid faces. 0 is the way the parent faces, 90 is a quarter turn to the right of that. Not allowed together with Up and Forward. With several numbers, each grid picks one at random. Write a number twice to make it twice as likely. | one or more numbers from -360 to 360, with spaces between them, in degrees. | The same way as the parent, or as Up and Forward set it. |

```xml
<Pinned Yaw="0 180">
  <Offset x="0" y="2.5" z="5" />
</Pinned>
```

### Pinned in SlotProfile

Places one grid at a fixed spot in or on its parent. With OnGround, on the ground beside it.

- **Goes into:** [`SlotProfile`](#slotprofile).
- **Keep in mind:** Without `OnGround="true"` it is only for dynamic grids, such as vehicles: no prefab that the slot can pick may have a static grid. Write only one of Scatter, Pinned and Line.
- **If left out:** The profile has no such placement.
- **If it has a mistake:** The profile isn't used, and neither is any slot that names it. The parent of such a slot isn't used either, unless the slot itself has `Required="false"`.
- **Can contain:** [`Up`](#up-in-pinned), [`Forward`](#forward-in-pinned), [`Offset`](#offset-in-pinned).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `OnGround` | With true, the grid stands on the ground at this spot beside the parent. Buildings need this. | true or false. | false. |
| `Yaw` | Which way the grid faces. 0 is the way the parent faces, 90 is a quarter turn to the right of that. Not allowed together with Up and Forward. With several numbers, each grid picks one at random. Write a number twice to make it twice as likely. | one or more numbers from -360 to 360, with spaces between them, in degrees. | The same way as the parent, or as Up and Forward set it. |

```xml
<Pinned Yaw="0 180">
  <Offset x="0" y="2.5" z="5" />
</Pinned>
```

## Line

### Line in Slot

A row of grids, such as a fence or a train.

- **Goes into:** [`Slot`](#slot).
- **Keep in mind:** Each grid follows the one before it, in the Direction of the row, and all face the same way. It needs either a Distance or an Offset, for its first grid. Write only one of Scatter, Pinned and Line. It replaces the whole placement from the SlotProfile.
- **If left out:** Use another placement, or the one from its SlotProfile.
- **If it has a mistake:** The slot isn't used. If it is a required slot, its parent isn't used either, and that can go up to the whole theme. If you add slots to another mod's theme and a required one has a mistake, none of them are used.
- **Can contain:** [`Offset`](#offset-in-line).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Distance` | How far away from the parent the first grid is placed. It can be on any side. Not allowed together with Offset. Measured from the edge of one grid's box to the edge of the other's, seen from above. A range such as 2-4 picks a random value from 2 to 4. | a number or a range such as 5-10, without spaces, in metres. | Use Offset instead. |
| `Yaw` | Which way the first grid faces. 0 is the way the parent faces, 90 is a quarter turn to the right of that. With FaceParent, 0 is straight at the parent and 180 is away from it. | a number from -360 to 360, in degrees. | A random direction. With FaceParent, straight at the parent. |
| `FaceParent` | With true, the front of the grid points at the parent. A Yaw then turns it further from there. | true or false. | false. |
| `Direction` | Which way the row runs, seen from its first grid: 0 is ahead, 90 to the right, 180 behind it, 270 to the left. | a number from -360 to 360, in degrees. | 0. |
| `Gap` | How much space is between two grids of the row. A range such as 2-4 picks a random value from 2 to 4. | a number or a range such as 5-10, without spaces, in metres. | 0. |

```xml
<Line Distance="25-60" Direction="90" FaceParent="true" />
```

### Line in SlotProfile

A row of grids, such as a fence or a train.

- **Goes into:** [`SlotProfile`](#slotprofile).
- **Keep in mind:** Each grid follows the one before it, in the Direction of the row, and all face the same way. It needs either a Distance or an Offset, for its first grid. Only if an anchor uses this profile, leave out both, and also Yaw and FaceParent. Write only one of Scatter, Pinned and Line.
- **If left out:** The profile has no such placement.
- **If it has a mistake:** The profile isn't used, and neither is any slot that names it. The parent of such a slot isn't used either, unless the slot itself has `Required="false"`.
- **Can contain:** [`Offset`](#offset-in-line).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Distance` | How far away from the parent the first grid is placed. It can be on any side. Not allowed together with Offset. Measured from the edge of one grid's box to the edge of the other's, seen from above. A range such as 2-4 picks a random value from 2 to 4. | a number or a range such as 5-10, without spaces, in metres. | Use Offset instead. |
| `Yaw` | Which way the first grid faces. 0 is the way the parent faces, 90 is a quarter turn to the right of that. With FaceParent, 0 is straight at the parent and 180 is away from it. | a number from -360 to 360, in degrees. | A random direction. With FaceParent, straight at the parent. |
| `FaceParent` | With true, the front of the grid points at the parent. A Yaw then turns it further from there. | true or false. | false. |
| `Direction` | Which way the row runs, seen from its first grid: 0 is ahead, 90 to the right, 180 behind it, 270 to the left. | a number from -360 to 360, in degrees. | 0. |
| `Gap` | How much space is between two grids of the row. A range such as 2-4 picks a random value from 2 to 4. | a number or a range such as 5-10, without spaces, in metres. | 0. |

```xml
<Line Distance="25-60" Direction="90" />
```

### Line in Anchor

A row of grids, such as a fence or a train.

- **Goes into:** [`Anchor`](#anchor).
- **Keep in mind:** Each grid follows the one before it, in the Direction of the row, and all face the same way. The Line of an anchor can't have a Distance, an Offset or a Yaw. It replaces the whole placement from the SlotProfile.
- **If left out:** The Line from its SlotProfile, otherwise a single grid.
- **If it has a mistake:** The theme isn't used.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `FaceParent` | Not needed, as an anchor has no parent to face. Only false is allowed. | false. | false. |
| `Direction` | Which way the row runs, seen from its first grid: 0 is ahead, 90 to the right, 180 behind it, 270 to the left. | a number from -360 to 360, in degrees. | 0. |
| `Gap` | How much space is between two grids of the row. A range such as 2-4 picks a random value from 2 to 4. | a number or a range such as 5-10, without spaces, in metres. | 0. |

```xml
<Line Direction="0" Gap="2-4" FaceParent="false" />
```

## Up

### Up in Structure

Which side of the prefab is its top, as a direction along the axes of its blocks.

- **Goes into:** [`Structure`](#structure).
- **Keep in mind:** Always write both Up and Forward, at a right angle to each other. Not allowed together with Yaw.
- **If left out:** Scrapyard finds it in the prefab, and Yaw can correct the front.
- **If it has a mistake:** The structure isn't used, and neither is anything that needs it.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `x` | To the right. A negative number is to the left. | a number. | Required. |
| `y` | Up. A negative number is down. | a number. | Required. |
| `z` | Backwards. A negative number is forwards. | a number. | Required. |

```xml
<Up x="0" y="0" z="1" />
```

### Up in Entry

Which side of the prefab is its top, as a direction along the axes of its blocks.

- **Goes into:** [`Entry`](#entry).
- **Keep in mind:** Always write both Up and Forward, at a right angle to each other. Not allowed together with Yaw. Only together with Prefab. An entry with Ref that has this isn't used.
- **If left out:** Scrapyard finds it in the prefab, and Yaw can correct the front.
- **If it has a mistake:** The structure isn't used, and neither is anything that needs it.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `x` | To the right. A negative number is to the left. | a number. | Required. |
| `y` | Up. A negative number is down. | a number. | Required. |
| `z` | Backwards. A negative number is forwards. | a number. | Required. |

```xml
<Up x="0" y="0" z="1" />
```

### Up in Pinned

Which way the top of the grid points, seen from the parent.

- **Goes into:** [`Pinned`](#pinned).
- **Keep in mind:** Always write both Up and Forward, at a right angle to each other. Not allowed together with Yaw or `OnGround="true"`.
- **If left out:** The grid is turned by Yaw, otherwise it faces the same way as the parent.
- **If it has a mistake:** The placement isn't used, and neither is the slot or profile it is written in.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `x` | To the right. A negative number is to the left. | a number. | Required. |
| `y` | Up. A negative number is down. | a number. | Required. |
| `z` | Backwards. A negative number is forwards. | a number. | Required. |

```xml
<Up x="0" y="1" z="0" />
```

## Forward

### Forward in Structure

Which side of the prefab is its front, as a direction along the axes of its blocks.

- **Goes into:** [`Structure`](#structure).
- **Keep in mind:** Always write both Up and Forward, at a right angle to each other. Not allowed together with Yaw.
- **If left out:** Scrapyard finds it in the prefab, and Yaw can correct the front.
- **If it has a mistake:** The structure isn't used, and neither is anything that needs it.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `x` | To the right. A negative number is to the left. | a number. | Required. |
| `y` | Up. A negative number is down. | a number. | Required. |
| `z` | Backwards. A negative number is forwards. | a number. | Required. |

```xml
<Forward x="0" y="1" z="0" />
```

### Forward in Entry

Which side of the prefab is its front, as a direction along the axes of its blocks.

- **Goes into:** [`Entry`](#entry).
- **Keep in mind:** Always write both Up and Forward, at a right angle to each other. Not allowed together with Yaw. Only together with Prefab. An entry with Ref that has this isn't used.
- **If left out:** Scrapyard finds it in the prefab, and Yaw can correct the front.
- **If it has a mistake:** The structure isn't used, and neither is anything that needs it.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `x` | To the right. A negative number is to the left. | a number. | Required. |
| `y` | Up. A negative number is down. | a number. | Required. |
| `z` | Backwards. A negative number is forwards. | a number. | Required. |

```xml
<Forward x="0" y="1" z="0" />
```

### Forward in Pinned

Which way the front of the grid points, seen from the parent.

- **Goes into:** [`Pinned`](#pinned).
- **Keep in mind:** Always write both Up and Forward, at a right angle to each other. Not allowed together with Yaw or `OnGround="true"`.
- **If left out:** The grid is turned by Yaw, otherwise it faces the same way as the parent.
- **If it has a mistake:** The placement isn't used, and neither is the slot or profile it is written in.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `x` | To the right. A negative number is to the left. | a number. | Required. |
| `y` | Up. A negative number is down. | a number. | Required. |
| `z` | Backwards. A negative number is forwards. | a number. | Required. |

```xml
<Forward x="1" y="0" z="0" />
```

## Footprint

### Footprint in Structure

Your own box for the grid, instead of the box around all its blocks. Use it for a grid with a long overhang, such as a crane.

- **Goes into:** [`Structure`](#structure).
- **Keep in mind:** Write two opposite corners of the box, Min and Max. They are measured from the middle of the bottom of the box around all blocks. Each value of Min must be smaller than the same value of Max. The middle of the bottom of your box becomes the new pivot.
- **If left out:** The box around all blocks is used.
- **If it has a mistake:** The structure isn't used, and neither is anything that needs it.
- **Can contain:** [`Min`](#min), [`Max`](#max).

```xml
<Footprint>
  <Min x="-20" y="0" z="-2.5" />
  <Max x="-15" y="40" z="2.5" />
</Footprint>
```

### Footprint in Entry

Your own box for the grid, instead of the box around all its blocks. Use it for a grid with a long overhang, such as a crane.

- **Goes into:** [`Entry`](#entry).
- **Keep in mind:** Write two opposite corners of the box, Min and Max. They are measured from the middle of the bottom of the box around all blocks. Each value of Min must be smaller than the same value of Max. The middle of the bottom of your box becomes the new pivot. Only together with Prefab. An entry with Ref that has this isn't used.
- **If left out:** The box around all blocks is used.
- **If it has a mistake:** The structure isn't used, and neither is anything that needs it.
- **Can contain:** [`Min`](#min), [`Max`](#max).

```xml
<Footprint>
  <Min x="-20" y="0" z="-2.5" />
  <Max x="-15" y="40" z="2.5" />
</Footprint>
```

## Pivot

### Pivot in Structure

Moves the pivot, the point by which the grid is placed.

- **Goes into:** [`Structure`](#structure).
- **Keep in mind:** Measured from the middle of the bottom of the box.
- **If left out:** The pivot is the middle of the bottom of the box.
- **If it has a mistake:** The structure isn't used, and neither is anything that needs it.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `x` | To the right. A negative number is to the left. | a number, in metres. | Required. |
| `y` | Up. A negative number is down. | a number, in metres. | Required. |
| `z` | Backwards. A negative number is forwards. | a number, in metres. | Required. |

```xml
<Pivot x="0" y="0" z="-1.25" />
```

### Pivot in Entry

Moves the pivot, the point by which the grid is placed.

- **Goes into:** [`Entry`](#entry).
- **Keep in mind:** Measured from the middle of the bottom of the box. Only together with Prefab. An entry with Ref that has this isn't used.
- **If left out:** The pivot is the middle of the bottom of the box.
- **If it has a mistake:** The structure isn't used, and neither is anything that needs it.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `x` | To the right. A negative number is to the left. | a number, in metres. | Required. |
| `y` | Up. A negative number is down. | a number, in metres. | Required. |
| `z` | Backwards. A negative number is forwards. | a number, in metres. | Required. |

```xml
<Pivot x="0" y="0" z="-1.25" />
```

## Min

The corner of the box with the smaller values: at the bottom left, in front.

- **Goes into:** [`Footprint`](#footprint).
- **Keep in mind:** Measured from the middle of the bottom of the box around all blocks.
- **If left out:** The structure isn't used, as a Footprint needs both corners.
- **If it has a mistake:** The structure isn't used, and neither is anything that needs it.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `x` | To the right. A negative number is to the left. | a number, in metres. | Required. |
| `y` | Up. A negative number is down. | a number, in metres. | Required. |
| `z` | Backwards. A negative number is forwards. | a number, in metres. | Required. |

```xml
<Min x="-20" y="0" z="-2.5" />
```

## Max

The corner of the box with the larger values: at the top right, behind.

- **Goes into:** [`Footprint`](#footprint).
- **Keep in mind:** Measured from the middle of the bottom of the box around all blocks.
- **If left out:** The structure isn't used, as a Footprint needs both corners.
- **If it has a mistake:** The structure isn't used, and neither is anything that needs it.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `x` | To the right. A negative number is to the left. | a number, in metres. | Required. |
| `y` | Up. A negative number is down. | a number, in metres. | Required. |
| `z` | Backwards. A negative number is forwards. | a number, in metres. | Required. |

```xml
<Max x="-15" y="40" z="2.5" />
```

## Offset

### Offset in Pinned

The spot for the grid, measured from the pivot of the parent.

- **Goes into:** [`Pinned`](#pinned).
- **Keep in mind:** With `OnGround="true"`, y isn't used and you can leave it out.
- **If left out:** The placement isn't used, as Pinned needs an Offset.
- **If it has a mistake:** The placement isn't used, and neither is the slot or profile it is written in.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `x` | To the right. A negative number is to the left. | a number, in metres. | Required. |
| `y` | Up. A negative number is down. | a number, in metres. | Required, but not with `OnGround="true"`. |
| `z` | Backwards. A negative number is forwards. | a number, in metres. | Required. |

```xml
<Offset x="0" y="2.5" z="5" />
```

### Offset in Line

A fixed spot for the first grid, measured from the pivot of the parent.

- **Goes into:** [`Line`](#line).
- **Keep in mind:** Not allowed together with Distance, or for an anchor. y isn't used, as the grid stands on the ground. If the first grid finds no room, the later ones are still placed.
- **If left out:** Use Distance instead.
- **If it has a mistake:** The placement isn't used, and neither is the slot or profile it is written in.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `x` | To the right. A negative number is to the left. | a number, in metres. | Required. |
| `y` | Up. A negative number is down. | a number, in metres. | Nothing changes, as it isn't used. |
| `z` | Backwards. A negative number is forwards. | a number, in metres. | Required. |

```xml
<Offset x="24" z="-12" />
```

## Conditions

### Conditions in Defaults

The planets on which the themes of your mod can spawn.

- **Goes into:** [`Defaults`](#defaults).
- **Keep in mind:** Conditions with nothing in them allow every planet.
- **If left out:** Every planet.
- **If it has a mistake:** Nothing from your mod is used.
- **Can contain:** [`Atmosphere`](#atmosphere), [`Planets`](#planets).

```xml
<Conditions>
  <Atmosphere>Required</Atmosphere>
</Conditions>
```

### Conditions in Theme

The planets on which it can spawn.

- **Goes into:** [`Theme`](#theme).
- **Keep in mind:** They replace all Conditions from Defaults. Conditions with nothing in them allow every planet. Not allowed together with `Mode="Extend"`.
- **If left out:** From Defaults, otherwise every planet.
- **If it has a mistake:** The theme isn't used.
- **Can contain:** [`Atmosphere`](#atmosphere), [`Planets`](#planets).

```xml
<Conditions>
  <Atmosphere>Required</Atmosphere>
  <Planets Allowed="EarthLike, Mars" />
</Conditions>
```

### Conditions in Entry

The planets on which it can spawn.

- **Goes into:** [`Entry`](#entry).
- **Keep in mind:** Conditions with nothing in them allow every planet.
- **If left out:** Every planet.
- **If it has a mistake:** The entry isn't used.
- **Can contain:** [`Atmosphere`](#atmosphere), [`Planets`](#planets).

```xml
<Conditions>
  <Planets Blocked="Pertam" />
</Conditions>
```

### Conditions in Anchor

The planets on which it can spawn.

- **Goes into:** [`Anchor`](#anchor).
- **Keep in mind:** Conditions with nothing in them allow every planet.
- **If left out:** Every planet.
- **If it has a mistake:** The theme isn't used.
- **Can contain:** [`Atmosphere`](#atmosphere), [`Planets`](#planets).

```xml
<Conditions>
  <Planets Allowed="EarthLike, Mars" />
</Conditions>
```

### Conditions in Slot

The planets on which it can spawn.

- **Goes into:** [`Slot`](#slot).
- **Keep in mind:** Conditions with nothing in them allow every planet.
- **If left out:** Every planet.
- **If it has a mistake:** The slot isn't used. If it is a required slot, its parent isn't used either, and that can go up to the whole theme. If you add slots to another mod's theme and a required one has a mistake, none of them are used.
- **Can contain:** [`Atmosphere`](#atmosphere), [`Planets`](#planets).

```xml
<Conditions>
  <Planets Blocked="Pertam" />
</Conditions>
```

## Atmosphere

Whether the planet needs an atmosphere. Required: it must have one. Forbidden: it must not have one. Any: both are fine.

- **Goes into:** [`Conditions`](#conditions).
- **If left out:** Both are fine.
- **If it has a mistake:** Whatever has these conditions isn't used. For the conditions in Defaults, that is your whole mod.
- **Its text:** Required, Forbidden or Any, with these capital letters. Spaces around the word don't matter. It can't be empty.

```xml
<Atmosphere>Required</Atmosphere>
```

## Planets

The kinds of planet on which it can spawn, such as EarthLike or Mars.

- **Goes into:** [`Conditions`](#conditions).
- **Keep in mind:** Write the kind of planet, not the name a player gave it. A planet that is both in Allowed and in Blocked is blocked.
- **If left out:** Every planet.
- **If it has a mistake:** Whatever has these conditions isn't used. For the conditions in Defaults, that is your whole mod.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Allowed` | Only these planets. Empty means all planets too. **If it has a mistake:** A mistyped name matches no planet, and you get no warning. | names, with commas between them. | All planets. |
| `Blocked` | Not these planets. Empty means none too. **If it has a mistake:** A mistyped name matches no planet, and you get no warning. | names, with commas between them. | None. |

```xml
<Planets Blocked="Pertam" />
```

## Rule

Fills certain blocks with items from a container type.

- **Goes into:** [`LootRules`](#lootrules). You can write it several times.
- **Keep in mind:** Rules are used in the order you write them, and each block is filled only once. Needs either Count or Fraction.
- **If left out:** The set fills nothing.
- **If it has a mistake:** This rule isn't used. The other rules still work.
- **Can contain:** [`Block`](#block), [`Datapads`](#datapads).

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Container` | The container type, which says what items there can be. Write its SubtypeId, from your own Data/ContainerTypes.sbc or from the game. **If it has a mistake:** This rule isn't used. That is also so if the container type has no items. | a name. | Required. |
| `Count` | How many of the matching blocks are filled in each grid, together with its subgrids. A range such as 2-4 picks a random value from 2 to 4. Not allowed together with Fraction. | a whole number or a range such as 3-4, without spaces. | Use Fraction instead. |
| `Fraction` | Which share of the matching blocks is filled in each grid, together with its subgrids. 0.5 is half of them. Any number above 0 fills at least one block. Not allowed together with Count. | a number from 0 to 1. | Use Count instead. |

```xml
<Rule Container="MyCargoLoot" Count="0-6">
  <Block Type="CargoContainer" Subtype="LargeBlockSmallContainer" />
</Rule>
```

## Block

A type of block that this rule fills.

- **Goes into:** [`Rule`](#rule). You can write it several times.
- **Keep in mind:** If you write several, the rule fills blocks that match any of them.
- **If left out:** The rule isn't used, as it needs at least one Block.
- **If it has a mistake:** This rule isn't used. The other rules still work.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Type` | The type of the block, such as CargoContainer. **If it has a mistake:** If it is empty, this rule isn't used. A type or subtype that the game doesn't have gives a warning and matches nothing. | a name. | Required. |
| `Subtype` | Only blocks with this subtype. Empty means all subtypes too. **If it has a mistake:** A type or subtype that the game doesn't have gives a warning and matches nothing. | text. | All subtypes. |

```xml
<Block Type="CargoContainer" Subtype="LargeBlockSmallContainer" />
```

## Datapads

Adds datapads to the loot of this rule.

- **Goes into:** [`Rule`](#rule).
- **If left out:** No datapads.
- **If it has a mistake:** There are no datapads. The rule still gives its other loot.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `From` | The DatapadSet that has the texts. | an id, or ModId/Id for one from another mod, without ',' and without spaces at the start or end. | Required. |
| `Chance` | The chance that a grid gets any datapads. 0.5 means 50 %. | a number from 0 to 1. | 1. |
| `Count` | How many datapads the grid then gets. Each goes into a different container. A range such as 2-4 picks a random value from 2 to 4. | a whole number or a range such as 3-4, without spaces. | 1. |

```xml
<Datapads From="SettlerStories" Chance="0.2" Count="1" />
```

## Datapad

One datapad of the set, with its title and text.

- **Goes into:** [`DatapadSet`](#datapadset). You can write it several times.
- **Keep in mind:** Title and text together can have at most 900 bytes. A plain letter counts as one byte, a letter such as ä as two. Emoji aren't allowed.
- **If left out:** The set gives nothing.
- **If it has a mistake:** This datapad isn't used.
- **Its text:** What the player reads on the datapad. You can indent the lines, as the indentation isn't shown. To show { or }, write it twice: {{ or }}. Don't write a comment inside the text. At most 999 characters. It can't be empty.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Title` | The name of the datapad in the inventory. To show { or }, write it twice: {{ or }}. | a title. At most 250 characters. | Required. |
| `Weight` | How often this datapad is picked, compared with the others of the set. With 0 it is never picked, and you get a warning. | a number of 0 or more. | 1. |

```xml
<Datapad Title="Day 41" Weight="2">We have water for six days. After that we walk to the depot.</Datapad>
```

## RemoveBlocks

Removes blocks from the prefab.

- **Goes into:** [`ProcessingRules`](#processingrules). You can write it several times.
- **Keep in mind:** Needs at least one of Name, Type and Subtype. If you write more than one, a block must match all of them. Capital letters matter.
- **If left out:** No blocks are removed.
- **If it has a mistake:** The whole set isn't used, and neither is any structure that uses it, also through its Profile or Defaults.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Name` | The name that the block was given in the terminal, as saved in the prefab. A block that was never renamed has no name here. **If it has a mistake:** If no block has this name, nothing happens, and you get no warning. | text. | Any name. |
| `Type` | The type of the block, such as Warhead. **If it has a mistake:** A type or subtype that the game doesn't have gives a warning and matches nothing. | text. | Any type. |
| `Subtype` | The subtype of the block. **If it has a mistake:** A type or subtype that the game doesn't have gives a warning and matches nothing. | text. | Any subtype. |

```xml
<RemoveBlocks Type="Warhead" />
```

## ClearInventories

Empties the inventories of blocks.

- **Goes into:** [`ProcessingRules`](#processingrules). You can write it several times.
- **Keep in mind:** Without Name, Type and Subtype it empties every block. If you write any of them, at least one can't be empty. If you write more than one, a block must match all of them. Capital letters matter.
- **If left out:** The items that were saved in the prefab stay in it.
- **If it has a mistake:** The whole set isn't used, and neither is any structure that uses it, also through its Profile or Defaults.

| Attribute | What it does | Value | If left out |
| --- | --- | --- | --- |
| `Name` | The name that the block was given in the terminal, as saved in the prefab. A block that was never renamed has no name here. **If it has a mistake:** If no block has this name, nothing happens, and you get no warning. | text. | Any name. |
| `Type` | The type of the block, such as Warhead. **If it has a mistake:** A type or subtype that the game doesn't have gives a warning and matches nothing. | text. | Any type. |
| `Subtype` | The subtype of the block. **If it has a mistake:** A type or subtype that the game doesn't have gives a warning and matches nothing. | text. | Any subtype. |

```xml
<ClearInventories Type="CargoContainer" />
```
