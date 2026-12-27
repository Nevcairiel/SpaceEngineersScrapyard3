# Loot and datapads

Loot needs two things: a container type that says what can be in a container, and a rule that says which blocks get it.

A container type is a definition of the game. Use one of the game's own, from its `Content/Data/ContainerTypes.sbc`, or
write yours in `Data/ContainerTypes.sbc`:

```xml
<?xml version="1.0"?>
<Definitions xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
  <ContainerTypes>
    <ContainerType CountMin="1" CountMax="4">
      <Id>
        <TypeId>ContainerTypeDefinition</TypeId>
        <SubtypeId>MyCargoLoot</SubtypeId>
      </Id>
      <Items>
        <Item AmountMin="2" AmountMax="15">
          <Frequency>1.0</Frequency>
          <Id>
            <TypeId>Component</TypeId>
            <SubtypeId>Motor</SubtypeId>
          </Id>
        </Item>
        <Item AmountMin="100" AmountMax="400">
          <Frequency>0.5</Frequency>
          <Id>
            <TypeId>Ore</TypeId>
            <SubtypeId>Ice</SubtypeId>
          </Id>
        </Item>
      </Items>
    </ContainerType>
  </ContainerTypes>
</Definitions>
```

`CountMin` and `CountMax` say how often the game picks an item for a container. It never reaches `CountMax`, so here it
picks one to three times. Motors are picked twice as often as ice. Some types of the game also give its own datapads,
such as `PersonalItemsMilitary`.

The rules are in a set. `Container` names the type. `MyLockerLoot` is a second type, which you write like the first:

```xml
<LootRules Id="BasicLoot">
  <Rule Container="MyCargoLoot" Count="0-6">                 <!-- up to six containers of each grid -->
    <Block Type="CargoContainer" Subtype="LargeBlockSmallContainer" />
    <Block Type="CargoContainer" Subtype="LargeBlockLargeContainer" />
  </Rule>
  <Rule Container="MyLockerLoot" Fraction="0.5">             <!-- half of its lockers -->
    <Block Type="CargoContainer" Subtype="LargeBlockLockers" />
    <Datapads From="SettlerStories" Chance="0.2" />
  </Rule>
</LootRules>
```

Name the set in `Defaults` to use it in your whole mod: `<Defaults Owner="SCRAP" Loot="BasicLoot">`.

- Without a `Subtype`, all blocks of the type match. The [authoring tool](#copy-a-block-selector) copies the `Block`
  line for you.
- Rules are used in the order you write them, and each block is filled only once.

## Which loot a grid gets

The first of these that you have written is used:

1. `Loot` of the structure, or of its profile,
2. `Loot` of the theme,
3. `Loot` in `Defaults`, of the mod of the theme. For a structure that an admin placed alone, it is the mod of the
   structure.

`Loot=""` means none.

## What ends up in a container

Items that you saved in the prefab stay in it, and count for the amount. If a type gives up to 1200 ice and the
container already has 1200, it gets no more. This is also true for structures without loot rules. To start with empty
containers, use a [processing rule](Processing-rules.md) with `<ClearInventories Type="CargoContainer" />`. It works
before the loot is added.

Everything with an inventory can be filled, also blocks that players can't open in the terminal:

```xml
<Block Type="CubeBlock" Subtype="Freight2" />
```

- A rule for a block without an inventory does nothing, and you get no warning. The old `DeadAstronaut` blocks have
  none, but `DeadBody01` to `DeadBody06` have one.
- Refineries and assemblers get loot into their input, and O₂/H₂ generators only take ice and bottles. Most items don't
  fit there.

## Datapads

A [datapad set](Content-elements.md#datapadset) has texts that players can find:

```xml
<DatapadSet Id="SettlerStories">
  <Datapad Title="Day 41">
    The pump failed again last night. Marta says the well is fine and it's the wiring.

    We have water for six days. After that we walk to the depot.
  </Datapad>
  <Datapad Title="Notice to all tenants" Weight="2">
    Rent is due on the first. No exceptions this season.
  </Datapad>
</DatapadSet>
```

A rule uses it with `Datapads`, as above. `Chance` is for each grid, and `Count` is how many datapads it gets. They go
into containers that got loot. Each text is used only once in a cluster.

- Write braces twice: `Door code {{4711}}` shows as `Door code {4711}`.
- Write `&amp;` for `&` and `&lt;` for `<`.
- `{{LOCG:DisplayName_Item_Ice}}` shows a text of the game in the language of the player, here `Ice`. The names are in
  the game's `Content/Data/Localization/MyTexts.resx`.
- Don't write a comment inside the text.
- Title and text together can have 900 bytes, and the title at most 250 characters. A plain letter is one byte, `ä` two,
  `界` three. Emoji don't work.

## Warnings about loot

| Warning | What it means and what to do |
| --- | --- |
| `none of the structures that can get this loot has a block the rule names` | Check the `Type` and `Subtype` of the rule. If they are right, the wrong structure or theme may use this set |
| `its Weight is 0, so it is never picked` | Give the datapad a weight, or remove it |
| `the datapad set has no entries` | The rule gives no datapads. Look for errors in the set |
| `every entry of the datapad set has a Weight of 0` | The rule gives no datapads. Give them a weight |
| `the set has no rule that can be used, so it fills nothing` | Correct the errors about its rules first |

## Check loot rules

The [SY Authoring Tool](Measure-a-build.md#use-the-sy-authoring-tool) shows what your rules match. Press the key for
Reload until the title is **Loot**. A right-click changes between Inspect, Preview and Overlaps.

### Copy a block selector

In **Inspect**, left-click a block with an inventory. This copies its line for your rule:

```xml
<Block Type="CargoContainer" Subtype="LargeBlockSmallContainer" />
```

Some blocks have no subtype, such as the large O₂/H₂ generator. **Matches every subtype of this type** warns you that
the rule then also fills the small one.

### Scan a build

In **Preview**, left-click any block of the build.

- A grid that Scrapyard has placed uses its own rules.
- For any other build, choose the rules with the mouse wheel first. Owners and processing rules are ignored then.

To use the same rules on another build, turn the wheel by one notch and click. In chat,
`/sy loot preview MyMod/BasicLoot` does the same.

| Message | What it means and what to do |
| --- | --- |
| **Selection unavailable.** | A part of Scrapyard failed to start. Load the world again. If it happens again, report it on the Workshop page, with the lines that have `Scrapyard: error:` in the log |
| **Scrolling too fast. Try again.** | Turn the wheel by one notch again |
| `Preview limit exceeded` | The build or the set is too large for the scan. Scan a smaller build. The set itself still works |

### Read the result

The markers on the blocks show how many rules match: a dash for none, a cyan plus for one, an amber diamond for two or
more. **Overlaps** shows only the diamonds. There the first rule in the set has the first choice.

- **Aim** and **Match** show the block you aimed at and its rules.
- **Eligible** counts the blocks that a rule can fill, not those that it will fill.
- **Omitted** counts rows and markers that didn't fit on the screen. The totals are still right.

`/sy loot clear` removes the result.
