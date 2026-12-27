# Loot and datapads

Loot is put into the containers of a cluster after it has spawned. What can be in a container is described by a
*container type*. This is a definition of the game, and you write it in your `Data/ContainerTypes.sbc`:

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

`Frequency` is how often an item is picked, compared with the others.

You can also use the game's own types. They are in the game's `Content/Data/ContainerTypes.sbc`. Many of them can also
give a datapad with one of the game's own stories, for example `PersonalItemsMilitary` and `BasicComponents`. You can't
prevent this with a rule. If you don't want these stories, write your own type.

A [loot rule](Content-elements.md#rule) says which blocks get which type. `Container` is the `SubtypeId` of the type. In
this example, `MyLockerLoot` is a second type that you write in the same way as the first:

```xml
<LootRules Id="BasicLoot">
  <Rule Container="MyCargoLoot" Count="0-6">
    <Block Type="CargoContainer" Subtype="LargeBlockSmallContainer" />
    <Block Type="CargoContainer" Subtype="LargeBlockLargeContainer" />
  </Rule>
  <Rule Container="MyLockerLoot" Fraction="0.5">
    <Block Type="CargoContainer" Subtype="LargeBlockLockers" />
    <Datapads From="SettlerStories" Chance="0.2" />
  </Rule>
</LootRules>
```

A set of rules ([`LootRules`](Content-elements.md#lootrules)) is only used where you name it. To use it in your whole
mod, write it in `Defaults` in the manifest: `<Defaults Owner="SCRAP" Loot="BasicLoot">`. A theme or a structure can
[use another one](#which-loot-a-grid-gets).

- **`Count` or `Fraction`** is how many of the matching blocks are filled in each grid. Its subgrids are included.
  - `Count="0-6"` fills any number from none to six.
  - `Fraction="0.5"` fills half of them. The result is rounded to the nearest whole number, but at least one block is
    filled if the fraction is above 0.
- **[`Block`](Content-elements.md#block)** names a type of block. Without a `Subtype`, all blocks of this type match.
  [The authoring tool](#copy-a-block-selector) copies this line for you.
- **The rules are used in the order you write them,** and each block is filled only once. A later rule can only use the
  blocks that are left.

## Which loot a grid gets

Scrapyard looks in these places. It uses the first `Loot` it finds, and only that one:

1. The structure itself, then its profile.
2. If the grid belongs to a cluster of a theme: the theme, then `Defaults` in the mod of the theme.
3. If an admin placed the structure alone: `Defaults` in the mod that defines this structure. This is also used for the
   grids in its slots, even if they are from another mod.

`Loot=""` means no loot.

## What ends up in a container

**Loot is added to what is already in the container.** The container type picks an amount for each kind of item. What
the container already has of this item is subtracted from that amount. For example, a container already has 1200 ice,
and the type gives at most 1200. It then gets no more ice.

- A prefab keeps everything that was in it when you saved it. If a container should only have loot, empty it first with
  a rule such as `<ClearInventories Type="CargoContainer" />` in the [processing rules](Processing-rules.md).
- **The game never reaches the `CountMax` of a container type.** With a `CountMin` of 1 and a `CountMax` of 4, a
  container gets one, two or three kinds of item. If you want up to 4, write 5.
- The type needs an `<Items>` list with at least one item. Without this element, the game itself fails while it loads
  your mod. If the list is empty, Scrapyard reports an error and doesn't use the rules with this type.

**Which blocks can be filled.** You can fill every block with an inventory. This includes blocks that a player can't
open in the terminal, such as the freight blocks and the dead bodies. For example, write
`<Block Type="CubeBlock" Subtype="Freight2" />`. `Freight3` and `DeadBody01` to `DeadBody06` work in the same way.

- The old `DeadAstronaut` blocks have no inventory. A rule for a block without an inventory does nothing, and you get no
  warning. If a block stays empty, check in the game whether it has an inventory at all.
- Damaged and unfinished blocks are filled too.
- **Only the first inventory of a block is filled.** For a refinery or an assembler, that is the input. It only accepts
  what the block can use, so most loot doesn't fit. Give an assembler ingots, or put the loot into a cargo container.
- An oxygen generator only accepts ice and bottles.
- Some containers get nothing, and no datapad either. This happens if a container is full, or already has as much as the
  type would give.

## Datapads

A [datapad set](Content-elements.md#datapadset) has texts for the game's datapads. A loot rule puts them into the
containers it fills:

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

To use the set, name it in [`Datapads`](Content-elements.md#datapads) in a rule, such as
`<Datapads From="SettlerStories" Chance="0.2" Count="1" />`. `Chance` is how likely it is that a grid gets any datapads.
`Count` is how many it gets. Each datapad goes into a different container that got loot. If there aren't enough of them,
the other datapads aren't used.

- In one cluster, each text is used only once. When all texts of a set are used, this cluster gets no more from it.
- The indentation that all lines have in common is removed. If a line is indented further than the others, its extra
  spaces stay. Blank lines between paragraphs stay.
- **Don't write a comment inside the text.** The game then drops everything before the comment. Scrapyard reports this
  as `split by a comment` and doesn't use the datapad. Put comments outside the element.
- **Write every brace twice.** `{{` gives `{`, and `}}` gives `}`. A single brace is an error. For example,
  `Door code {{4711}}` shows as `Door code {4711}`.
- **You can use words that the game translates.** The game has a name for each of its texts, such as
  `DisplayName_Item_Ice`. Write it as `{{LOCG:DisplayName_Item_Ice}}`. Each player then reads the word in their own
  language, in English `Ice`. You find the names in the game's `Content/Data/Localization/MyTexts.resx`. The length of
  the text can change, so stay well below the limits.
- If the container already has a datapad with the same title and text, the two show as one item with the amount 2.

**How long a [datapad](Content-elements.md#datapad) can be.** A datapad above one of these limits isn't used, and you
get an error. The others of the set aren't affected:

| Limit | What to do |
| --- | --- |
| Title and text together: 900 bytes. A plain letter is one byte, `ä` is two, `界` is three. Mostly this is the limit you reach first | Shorten the text, or tell the story in two datapads |
| Title: 250 characters | Shorten the title |
| Text: 999 characters. A line break counts as one | Shorten the text |
| No emoji and no other rare characters, such as old scripts | Remove them |

## Warnings about loot

`/sy errors` can list this:

| Warning | What it means and what to do |
| --- | --- |
| `none of the structures that can get this loot has a block the rule names` | Check the `Type` and `Subtype` of the rule. If they are right, the wrong structure or theme may use this set |
| `its Weight is 0, so it is never picked` | This datapad is never used. Give it a weight, or remove it |
| `the datapad set has no entries` | The rule gives no datapads. Look for errors in the set |
| `every entry of the datapad set has a Weight of 0` | The rule gives no datapads. Give the datapads of the set a weight |
| `the set has no rule that can be used, so it fills nothing` | A structure, theme or `Defaults` uses this loot set, but it has no rules left. If there are errors about its rules, correct them first |

You also get a warning for a type of block that the game doesn't have. It may belong to a mod that isn't loaded. If a
container type is missing or has no items, the rule isn't used.

## Check loot rules

You can check your loot rules with the [SY Authoring Tool](Measure-a-build.md#use-the-sy-authoring-tool). As an admin,
equip it and press **Reload** until the title is **Loot**. A right-click changes the mode: **Inspect → Preview →
Overlaps → Inspect**. A left-click uses the mode on the block at the crosshair.

### Copy a block selector

In **Inspect**, aim at a block with an inventory and left-click, or type `/sy loot inspect`. When you see **Sent to
clipboard**, paste the text into your `<Rule>`. For a small cargo container of a large grid, it is this:

```xml
<Block Type="CargoContainer" Subtype="LargeBlockSmallContainer" />
```

- Some blocks of the game have no subtype. For example, the large O₂/H₂ generator gives
  `<Block Type="OxygenGenerator" />`. You then see the warning **Matches every subtype of this type**. It means that the
  rule also fills the small generator.
- With armour and other blocks without an inventory, your clipboard stays as it is.
- You can't aim at a block without collision, such as a camera, a sensor or a control panel. Inspect takes the block
  behind it.
- If the grid changes in the meantime, aim again and try once more.

### Scan a build

Switch to **Preview**. You can aim at any block of the build, also at armour.

- **A grid that Scrapyard has placed:** left-click. The tool uses the grid's own loot rules. Parts that split off are
  included. The panel says how many grids aren't included because a player has claimed them. You can't choose other
  rules for such a grid, neither with the mouse wheel nor in chat.
- **Any other build:** turn the mouse wheel to choose the **Loot rules**. Wait until the name shows, then left-click.
  Turning the wheel alone doesn't start a scan. The result shows what would happen if Scrapyard placed this build:
  - It only covers the grids that are joined to the one you aim at.
  - It ignores whether a player owns the build.
  - It doesn't remove blocks with processing rules. So a rule with `Count` or `Fraction` can have more blocks to choose
    from than on a spawned copy.

While you see a scan, click again to use the same rules once more on the same build. To use them on another build, turn
the wheel by **one notch** in either direction, then click. The first notch only brings back the set you had. More
notches change it. If you switch to Inspect and back, your choice is gone and you see the last scan again.

In chat, use `/sy loot preview` or `/sy loot overlaps` for a grid that Scrapyard has placed. For another build, name the
set each time, for example `/sy loot preview MyMod/BasicLoot`. The short name is enough if only one mod has it.

| Message | What it means and what to do |
| --- | --- |
| **Selection unavailable.** | A part of Scrapyard failed to start in this world. Load the world again. If it happens again, it isn't the fault of your content. Report it on Scrapyard's Workshop page, with the lines that have `Scrapyard: error:` in the game's log. If you play on a server, use the log of the server. The log of your own game is the newest `SpaceEngineers_….log` in `%AppData%\SpaceEngineers` |
| **Scrolling too fast. Try again.** | Turn the wheel by one notch again |

### Read the result

**Aim** is the block you aimed at. **Match** shows up to three rules that match it, with their containers. If you see
**More**, run the same scan in chat for the full list. Each block counts once, even if it has two inventories. If
several lines of one rule match, the rule also counts once.

| Marker | Matching rules |
| --- | --- |
| Dash | None |
| Cyan plus | One |
| Amber diamond | Two or more |

Right-click in Preview to switch to **Overlaps**. You then only see the diamonds. The totals stay the same.

- **Eligible** counts the blocks that a rule could fill. An earlier rule may not use a block and leave it for a later
  one. A scan never creates loot, reads items or changes an inventory.
- **Cluster loot pending at scan** means that Scrapyard hadn't filled all containers of the cluster yet. You can ignore
  it.
- A result shows at most eight rows of rules and 48 markers. **Omitted** says how many are missing. For a large build,
  use the totals. If markers are missing on a server, move closer and scan again. A marker is also missing if it would
  be behind a panel, at the edge of the screen or too close to another one.
- A build can be [too large](Measure-a-build.md#builds-the-tool-refuses) for Inspect and for a scan.
- A set of rules can also be too large for a scan. The message `Preview limit exceeded` names the limit. Scan a smaller
  build with some of the blocks then. The set itself still works, because only the scan has these limits:
  - 256 rules,
  - 4096 `Block` lines,
  - 65,536 when you multiply the number of `Block` lines by the number of block types in the build.

If you add or remove a block on the build, the scan ends. If you put the tool away, its controls are hidden and the
result stays. If you keep the tool away for about a minute, the result is cleared. `/sy loot clear` clears the scan at
once. It doesn't affect the other tools or your clipboard.
