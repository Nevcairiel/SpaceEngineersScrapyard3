# Content: finding, reading and measuring it

How the engine finds the content files of a mod, reads them and works out what a prefab is, and what the game forces on
it there. What the elements mean to an author stands in the [wiki](../../wiki/Home.md), why they are as they are in the
[design](../Design.md#4-content-model).

Where no version of the game is named, it wasn't noted for what was read in its code. The automatic tests of the schema
ran on 1.211.019. What is called *tested* on this page is tested in the game by the cases `content-files-readable` and
`example-content-loads`.

- [Finding the files](#finding-the-files)
- [What the game's XML reader does](#what-the-games-xml-reader-does)
- [How a load runs](#how-a-load-runs)
  - [Unknown names](#unknown-names)
  - [Ids and references](#ids-and-references)
  - [A mod that is not there](#a-mod-that-is-not-there)
  - [Extensions](#extensions)
  - [The checks over all mods](#the-checks-over-all-mods)
- [The schema](#the-schema)
  - [Where it stands](#where-it-stands)
  - [Fields and what the readers add](#fields-and-what-the-readers-add)
  - [Rules of the XSD generator](#rules-of-the-xsd-generator)
  - [The reference of the wiki](#the-reference-of-the-wiki)
  - [Changing the format](#changing-the-format)
  - [Tests with valid content](#tests-with-valid-content)
- [Pools](#pools)
- [The frame of a piece](#the-frame-of-a-piece)
  - [Saved prefabs are tilted](#saved-prefabs-are-tilted)
  - [Which block the game takes the facing from](#which-block-the-game-takes-the-facing-from)
  - [How the engine finds the frame](#how-the-engine-finds-the-frame)
  - [How the game places its own structures](#how-the-game-places-its-own-structures)
- [Measuring a prefab](#measuring-a-prefab)
  - [Boxes](#boxes)
  - [What the prefab file says](#what-the-prefab-file-says)
  - [Tolerances of the warnings](#tolerances-of-the-warnings)
  - [Checking the measures](#checking-the-measures)
- [How the old mods placed a prefab](#how-the-old-mods-placed-a-prefab)
- [Left on purpose](#left-on-purpose)

## Finding the files

- A script mod can't add definition types of its own to `.sbc` files, and it can't list a folder. So a manifest at a
  fixed path, `Scrapyard/Manifest.xml`, names the other files.
- `MyAPIGateway.Session.Mods` holds the world's mods in the order of the world's mod list, local mods included, with
  `Name` as written there (tested on the dedicated server).
- `MyAPIGateway.Utilities.FileExistsInModLocation(path, modItem)` and `ReadFileInModLocation(path, modItem)` read any
  file in the folder of a loaded mod, except under `Data/Scripts`. Paths work with `/` and with `\`. A missing file
  gives `false` from the first and an exception from the second (tested).
- Content files must not sit under `Data/`. The game parses every `.sbc` there as definitions and rejects elements it
  doesn't know.
- **A mod needs a `Data` folder, though it may be empty.** One without it is listed and can be read, but the game logs
  `MOD_CRITICAL_ERROR: <mod>` three times while it loads definitions ("MOD PARTIALLY SKIPPED", a null reference in
  `MyDefinitionManager.LoadDefinitions`). Seen in the server's log.
- `MyAPIGateway.Session` with its `Mods` and `IsServer`, and `MyAPIGateway.Utilities`, can be used in the `LoadData` of
  a session component on the dedicated server (tested). So the content is loaded there, on the server only
  (`ScrapyardSession.LoadData`). How long the prefabs take stands in the [notes on grids](grids.md).
- The game itself only spawns spawn groups that are flagged `IsCargoShip`, `IsEncounter` or `IsPlanetaryEncounter`. All
  three are false by default. So files with old spawn groups can be deleted safely.

## What the game's XML reader does

`MyAPIGateway.Utilities.SerializeFromXML<T>` uses the standard .NET `XmlSerializer`, with `XmlReader.Create` on a string
reader (read in game version 1.211.019). It works with classes that are defined in a mod's script assembly (tested).

- **Unknown attributes and elements are ignored without a word.** `SerializeFromXML` doesn't give access to the
  serializer's events for unknown nodes, so the loader has to [find such names itself](#unknown-names).
  `XmlAnyAttribute` and `XmlAnyElement` are whitelisted, but the field types they need (`System.Xml.XmlAttribute` and
  `XmlNode`) are not. `Regex` is.
- Broken XML throws `InvalidOperationException` (tested).
- A literal line break in an attribute arrives as a space, an escaped one (`&#10;`) as a line break. An attribute that
  is missing is null (tested). The reader itself refuses `&#0;` and `&#x1F;`. The whole file is lost then, and the
  builder has no field for which it could fall back.
- **An element with an `xmlns` of its own** below the root is left out without a message, as it is in another namespace.
- **Text that is split loses a part, or the file.**
  - In an element that is read with `XmlText`, such as `Datapad`, only the piece after the last comment or processing
    instruction is read. The rest is dropped without a word.
  - In an element that is read as a plain string, such as `File` or `Atmosphere`, a comment or a processing instruction
    makes the serializer throw. The whole file is then not used.
  - A CDATA section beside text is joined with it and nothing is lost, so the unknown-name scan lets it through.
- Whitelisted serialization attributes include `XmlInclude`, `XmlElement`, `XmlAttribute`, `XmlArray`, `XmlArrayItem`,
  `XmlEnum`, `XmlIgnore`, `XmlRoot`, `XmlText` and `XmlType`.
- **Every attribute of ours is read as text** and parsed by the loader. A wrong value then gives a message of the
  loader's own, with the attribute, the text and what was expected, and doesn't fail the whole file. It also allows
  ranges such as `Count="3-4"`. The serializer could only take those as separate `Min` and `Max` attributes.
- A list of several types needs `XmlInclude` or one element name for each type. The schema uses element names.

## How a load runs

`ContentLoader.Load` reads each mod (`ContentFileReader`), builds its definitions (`DefinitionBuilder`) and fills in the
values from profiles and defaults (`ValueResolver`). Then it merges all mods (`RegistryMerger`) and checks the result
(`ContentValidator`). It never throws. `ScrapyardSession.Content` holds the result, and every message goes to the log.

- **The registry changes once more after `LoadData`.** The game creates the factions that mods define only later, so
  `OwnerCheck` runs in `BeforeStart` and takes out themes without a usable owner. If it has something to say, the
  summary line is logged a second time.
- **The loader holds back what reading a mod has to say** until its manifest id is known to be free. Of two mods with
  one id the first is used, and messages about the files of the second would only mislead. The second gets one error,
  under the name of the mod.
- **Every mod that is left out is treated alike,** whatever the reason: an error in the manifest, a wrong
  `SchemaVersion`, wrong `<Defaults>` or an exception while building. Its id stays in `ContentRegistry.Known`, with null
  as its content. So a reference to it says that the content of that mod is not used, and not that no loaded mod has the
  id. A mod whose id can't be read or is taken is only counted (`LeftOutWithoutId`).
- `ContentRegistry.Disabled` is computed. It adds what the mods rejected while building and resolving, a skipped
  extension included, to what was taken out later (`TakenOut`, by the validator and by `RemoveTheme`).
- Only the loader deals with two mods that have one manifest id. The merger and the resolver take every mod as having an
  id of its own.
- A loot rule keeps its place as written (`LootRule.Number`), so that every step names it alike, also after others were
  left out.
- `ContentFileReader.RootName` removes all comments with a regex before it looks for the first element. A file with very
  many unfinished `<!--` makes that slow, as each one searches to the end. This was read in our code and never measured.
  It is accepted here, since content files come with a mod. Don't use `RootName` for text from outside. The reader of
  the settings goes forward once instead and stops at the first unfinished piece.

### Unknown names

`UnknownNameScan` goes over the text of a file with regular expressions and compares each name with `KnownNames`. That
index is built from the [schema](#the-schema) on first use.

- It returns where the problems are, as paths such as `Pool[2]/Entry[0]`. The number is the place among the siblings of
  the same name, from 0. `DefinitionBuilder` walks the XML classes in the same order and so finds the element again.
  Both must count alike.
- Because the serializer leaves out an element with its own `xmlns`, the scan reports it and does not count it.
- `DefinitionBuilder` leaves out whatever holds such a name. `UnknownNameScan.LeftOutOnTheirOwn` lists the parts that
  can go without the definition around them. `Cost` turns a path into the end of the message.
- `Signal` is the exception. A wrong name inside it only warns, and its valid fields stay. A `Signal` written twice is
  ignored in all its copies. These messages don't go through `Cost`.
- `<Settings>` directly in a manifest is an error, but doesn't cost the mod its other content.
- A part that holds an unknown name (a placement, a vector, `<Datapads>`) is not parsed at all. So a mistyped attribute
  is reported once, as the unknown name, and not again as a missing value.
- The scan also reports text that the game's reader would drop: text in an element that takes none, where a CDATA
  section counts as text, and text that a comment or a processing instruction splits.

### Ids and references

What an id means is in the [design](../Design.md#41-discovery-and-loading). `ContentIds` holds the rules.

- The registry is keyed by `ModId/Id`. A reference that a definition writes becomes such a key when it is read. One in a
  profile or in `<Defaults>` becomes one when the values are resolved, with the mod that wrote it. So nothing can clash
  between mods, and the merger only adds.
- A message shows a key without the mod id if it is the reading mod's own (`ContentIds.Shown`).
- **A pool made from the entries of a slot** gets an id that no author can write, as it holds a `/`:
  `<owner id>/#slot<n>`. For a theme it is `<owner id>/#theme-anchor` and `<owner id>/#theme-slot<n>`. For the `n`-th
  extension that a mod writes for a theme it is `<owner id>/#theme-extension<n>-slot<k>`. The mod id stands in front of
  it in the key. `ContentIds.IsGenerated` tells these pools by the further `/`.
- Such a pool belongs to its slot (`SlotDef.OwnPool`) and is in the registry exactly as long as the slot is.
- **Nothing that is saved with the world may hold the key of such a pool.** It holds the number of the extension in the
  order written, so it changes when an author reorders the elements.

### A mod that is not there

- `Missing` has the one wording for why something is not there, for references, profiles and the targets of extensions.
  It also tells whether the reason is a mod that isn't there.
- In that case nothing is logged for each place. `ModContent.Needs` keeps one error for each needed mod and rewrites its
  text as places are added: the count, and one place as an example. A place that names the mod itself is shown before
  one that only follows from another, and among those the first by name. So the text doesn't depend on the order of
  loading.
- The resolver and the validator both feed it. A pool or a structure that goes for that reason alone is covered by the
  same error (`_goneFor` in the validator).
- A mod is only told that it uses content of mod X for places that name X or that follow from its own definitions. If
  the definition of another mod lacked X, it gets the usual message at its entry or slot.

### Extensions

- What a mod adds to its own pool or theme counts as written there. An own theme extension that can't be used rejects
  the theme, and an own pool extension passes on that it lost entries (`PoolDef.LostEntries`). Such an extension is
  never skipped or counted on its own.
- Extensions of other mods are noted at their target (`Definition.ExtendedFrom`), one for each element. So each is told
  and counted when the target goes.
- An extension of another mod can only cost itself. This is why several checks run twice, first without what others
  added.

### The checks over all mods

**The order in `ContentValidator.Run` matters:**

1. Content that nothing refers to and conditions that never hold are looked for first, on the content as written.
2. The datapad, loot and processing sets come before the prefabs, as measuring has to know what processing removes.
3. The prefabs are measured, and the container types are checked.
4. Cycles and dead references go before the anchor check, as that looks at the pools as they end up.
5. The pinned slots that a structure or a theme has of its own go before the anchors. The slots and entries that other
   mods added come after them.
6. What the extensions of other mods lost (`DropDeadExtensionEntries`, `DropDeadExtensionSlots`) comes when everything
   about the targets is settled. That keeps the result independent of the order of the mods.
7. Pools of slots that are gone are removed, and the held-back warnings are given last. "Nothing refers to this" is only
   said to a mod without errors, as what it got wrong may be what named the thing.

- A pool is judged by its own entries only, never by what others added.
- **The cycle check** is Tarjan's search over pools and structures. It keeps a stack of its own, so that a long chain of
  pools can't overflow the program's. It runs once without the extensions of other mods and once with them. A cycle that
  exists only through an extension so costs the extension and not the target.
- **The warning about a loot rule that fills nothing** looks at the structures that can get the set, whichever mod they
  are from, as Hendrik decided. Looking at all structures of the set's own mod was tried and was wrong both ways. It
  said nothing about a set that only one structure names when some other structure of the mod had the block. And it
  warned a mod whose set is only used by the structures of other mods.
- **The warning about a pinned offset "far outside" its parent** starts one longest side of the parent's box beyond that
  box. The number was picked and only tried on the example content. If it warns about a pin that is meant, or misses a
  wrong sign, change it. Nothing else rests on it.
- **A scatter distance over 10,000 m only warns** (`ContentRules.ScatterWarning`). It is meant to catch a wrong unit or
  a zero too many and is no limit. The number is a guess far above real use. The warning comes once for the place that
  states the distance, not for each slot that inherits it.

## The schema

### Where it stands

The schema is in `Engine/Content/Schema`:

- `ContentSchema*.cs` has the elements in their contexts: parents, children, purpose, what happens when one is left out.
- `Fields.cs` has the attributes, with what is expected and what a wrong value costs.
- `ContentRules.cs` has the limits and the built-in values.

The classes in `Engine/Content/Xml` stay what the serializer fills. A mod can't use reflection to compare the two, so
the unit tests do it, in both directions. `Scrapyard.xsd` is generated from the catalogue, and the game never reads it.

`mods/ScrapyardExample/Scrapyard` shows the main parts of the schema in use. `mods/ScrapyardExampleAddOn` shows what a
mod can do with the content of another: `Mode="Extend"`, references with a mod id and entries written in a slot. The
unit tests and the in-game case `example-content-loads` load both.

For code that uses the catalogue:

- Use `Find(null, root)` or `Find(parent, name)`, with the exact case of the XML. An element is known by its name and
  its direct parent.
- Follow `Children`, but ask `ChildUse` for what is restricted in that context, such as an offset under the line of an
  anchor.
- A walk needs a set of visited elements. An inline entry can hold a slot, which holds entries again.
- `Attribute(name)` and `Text` give the facts about a value, and `Omission` says what applies without it. Where a value
  in the registry really came from is in its `ValueOrigins`.
- The catalogue must not use `KnownNames` while it is built, as that index is built from it. It holds the forbidden
  placements too, so that the checks behind the scan can still explain them.

### Fields and what the readers add

A `Field` is the one place for the syntax of a value: its name, conversion, expected input, fallback and message. The
builder and the catalogue use the same one, through `SchemaValue.Binding`, so the editor's text and the loader's message
can't drift apart. The readers use the fields directly and don't search the catalogue. The field reports what is wrong.
The builder decides what that costs: the entry, the slot, the set or the mod.

What needs more than one value stays with the readers:

- Structures and pools: a prefab name used as an id, no second message for a mistyped name, advice on ids with a mod id,
  duplicates, who owns an extension, structures written in a pool, `Yaw` against `Up` and `Forward`, `Ref` against
  `Prefab`.
- Slots: which placement is read and that there is only one, what `OnGround` allows, and whether `Required` can be told.
- Sets: missing against empty `Atmosphere`, planets that are both allowed and blocked, `Count` against `Fraction`,
  whether a mistake costs the rule or only its datapads, the limits of title and body together, and a processing set
  that goes as a whole.
- `SlotRules` checks what depends on the final values, after the profile. For example `Count="0"` and `Chance="0"` on an
  anchor can be parsed, and the effective minimum of both is 1. `SchemaValue.Minimum` has the effective one,
  `Rule.Minimum` the one for reading.

Traps:

- An optional value from a profile must stay null when it isn't written. Only then do an explicit `0`, `false` or empty
  text survive the resolving.
- The bounds of a single number are checked as `double`, before it becomes a `float`. The parts of a vector are
  converted first and then checked for overflow.
- `Processing` is a list, and each bad item gets a message of its own. A bad one never hides a later one.

### Rules of the XSD generator

The generator is `projects/ContentSchema/EditorSchema.cs`. The XSD may let a mistake through, but it must never reject
content that the loader takes without a message. (It does reject what the loader warns about and ignores, such as a
wrong colour of a marker.) These rules follow from that and look like gaps:

- **It writes no default and no fixed values.** An editor or parser could fill them in. The loader has to see that a
  value was left out, as it then takes that of the profile or the theme. The default stands in the description instead.
- **The order of children stays free.** `xs:all` does that, but only for children that come once, and XSD 1.0 can't mix
  those with repeatable ones there. Such an element gets a repeated `xs:choice`. So the editor doesn't notice a second
  copy of a child that may come once. The loader does.
- **A value is only restricted where the pattern covers every form the loader accepts.** Otherwise it is a plain string,
  and its limits stand in the description.
- **Numbers are patterns on `xs:string`,** not `xs:decimal`, as some XSD processors have a finite decimal precision.
- **The pattern of `Atmosphere` allows the whitespace the loader trims,** with the Unicode spaces and U+0085. That last
  one is written as the character reference `&#x85;`, as an editor may turn the character itself into a line break.
- **A forbidden use is left out of the XSD but stays in the catalogue** (`Presence.Forbidden`). So the loader can say
  that it isn't allowed there, instead of calling the name unknown. A use that only warns (`Presence.Ineffective`) stays
  visible in the XSD, with an "Ignored example".
- A text that may not be empty gets a minimum length. `Loot` and `Processing` may be empty, as that clears what they
  would inherit.
- **Each part of a description is an `xs:documentation` of its own.** The extension "XML" by Red Hat for Visual Studio
  Code turns every line break and indentation in one into a single space, but shows several as paragraphs.
- **The tags of an example are escaped twice,** as that extension takes the text for HTML and drops what looks like a
  tag. An editor that shows the text as it is then shows `&lt;`. So the other texts name an element without its
  brackets.

Both the .NET validator and the Xerces of Java 21 accepted the example documents (checked on an earlier state of the
schema). The descriptions were read as that extension gives them, by asking its language server (0.40.1) for the texts of
a file. Nobody has looked at them in the window of an editor.

**That extension keeps a schema from the web for good.** It downloads it into `.lemminx\cache` in the user's folder and
never asks again (read in its source, and tested with its language server 0.40.1). It has no command to clear that. Only
deleting the folder brings a newer schema, which is why the wiki says so.

### The reference of the wiki

The pages [Content elements](../../wiki/Content-elements.md), [All settings](../../wiki/All-settings.md) and [All
commands](../../wiki/All-commands.md) are made by the same project from `ContentSchema`, `SettingsCatalogue` and
`CommandCatalogue`. So a text is changed in the catalogue and never on the page.

- **Each place of an element has a complete part,** even if it differs from another in one value. A text for several
  places would be wrong for one of them as soon as the schema changes. Only places that agree in everything share one.
- **The unit tests read the finished pages back** (`WikiReferenceTests`) and compare them with the catalogues, line by
  line and cell by cell. A comparison with the generator alone would let its own mistakes pass.
- GitHub splits a row of a table before it reads the code in it. So a `|` needs a backslash in code as well.
- `SchemaText` has what the XSD and the page both say about a value.

### Changing the format

Change these together:

1. the class in `Engine/Content/Xml`,
2. the catalogue, with the value in `Fields.cs`, and use the same field in the builder,
3. the content in `projects/ScrapyardUnitTests/Content/SchemaExamples` and `Content/Complete`,
4. both copies of the XSD, in `mods/ScrapyardCore` and `mods/ScrapyardExample`, and the reference in `wiki`.

Checks that depend on inherited values stay in the resolver. The first of these commands writes both copies of the XSD
and the three pages, also after a change to a setting or a command. The second reports a missing or stale file with an
exit code other than 0 and writes nothing. Run them from the root of the repository:

```powershell
dotnet run --project projects/ContentSchema -- --write
dotnet run --project projects/ContentSchema -- --check
```

Building and testing never write these files. The unit tests compare them with the generator byte for byte.

The examples in the XSD and on the page come from the mods `MyMod` and `OtherMod` in `SchemaExamples`, found by
`ExampleKey`. Authors read them, so names and values are those of the wiki, and nothing else is tested with these files.
The first of each element and attribute is taken, so a short and typical one has to stand first. What isn't there comes
from `SchemaExamples/Restricted.xml`: uses that are ignored or forbidden. That file is no valid content and gives errors
on purpose.

### Tests with valid content

- `CompleteContentTests` loads two sets through the real loader, with made-up prefabs. *Complete* is a mod and its
  add-on that write every element and attribute. In *Workshop* values replace those of profiles and defaults.
- The tests write out every public field of everything in the registry and compare it with `Expected.txt`. For
  *Complete* they also fail if a name of the schema is not used, or if a field of a definition never gets a value. So a
  new attribute or field has to go into the files and the expected text.
- `Origins.txt` holds where each inherited value came from, as origins are properties and not in the other text. It
  finds what `Expected.txt` can't: an override that is lost while the profile has the same value. **After adding an
  inherited field, add its name to `OriginsOf`,** and check the new rows against the XML.
- These sets can't find a change that leaves both the fields and the sources as they were.

## Pools

An entry that names a pool and has no `Weight` weighs what is in that pool.

- **The sum is worked out at the draw,** by `PoolPick.WeightOf`. It depends on the planet, whose conditions can close
  entries, and on whether a piece must be given. If it must, the `NothingWeight` of the inner pool doesn't count. The
  sum isn't stored, as pools are only a few levels deep.
- `PoolEntry.Weight` stays 1 where none is written. The content checks that ask for a weight above 0 rely on that.
  `ExplicitWeight` tells the two apart.
- An entry that names a pool with nothing to give is passed over like one whose conditions fail. A pool of only
  "nothing" so doesn't add to the share of nothing.
- `/sy show pool` has no planet. Its sum counts every entry and the `NothingWeight`.

## The frame of a piece

Every piece has one frame: up, forward and a pivot. The [design](../Design.md#42-definition-types) says how it is
chosen. This is what the game does, and why the engine measures as it does.

### Saved prefabs are tilted

- 205 of the 208 planetary prefabs of the old mod have a first grid whose saved `PositionAndOrientation` is not upright.
  Hangar #01, for example, has its up at (-0.249, -0.040, 0.968). So nothing may be measured in the frame it is saved
  in.
- `MyPrefabDefinition.BoundingBox` and `BoundingSphere` are built in the saved frame. `InitLazy` turns each grid's
  `CalculateBoundingBox()` by its saved matrix (read in the game's code). **Don't use them** for the bottom or the
  footprint.

### Which block the game takes the facing from

Vanilla `MyPrefabManager.SpawnPrefabInternalSetProperties` turns a prefab by one of its blocks when
`SpawningOptions.RotateFirstCockpitTowardsDirection` is set. That block is not simply "the first cockpit, else the first
Remote Control". Read in the game's code, it picks over all grids of the prefab:

1. Working cockpits are sorted, the main cockpit first, then those that can control a ship. Any `MyCockpit` counts, so
   seats, beds and cryo chambers too.
2. The top one is used only if it can control a ship, or if there is no Remote Control.
3. Otherwise a Remote Control is used, working or not. The game means to prefer the main one, but its comparer is wrong:
   it compares the main flag of one block with the cockpit flag of the other. With several, the pick depends on how the
   sort works inside. Simulated with .NET's `List.Sort`, with two or three the main one is taken, but of two main ones
   the second. With four or more it is always the first.
4. Otherwise the first flight movement (AI) block is used.

So a passenger seat, a bed or a toilet loses to a Remote Control, and a cockpit that doesn't work is ignored. Ties are
broken by the order of the blocks on the live grid. That set is filled in the order of the file, so in practice it is
that order, but nothing guarantees it.

LiteNPCSpawner repeats the rule on the builders (`GetMatrixForMainControllerInPrefab`).

### How the engine finds the frame

`OrientationPick` follows the rule above, with these differences:

- **The main grid is asked first,** and all grids together only if it gives no block. In 11 of the 208 old prefabs this
  picks another block than the game would, as a working cockpit on a moving part would beat the Remote Control on the
  static base: Tower Crane #02 to #08, Excavator #03, Rail Ballast 3B, Rail Bridge 3B and Warehouse #01. This was worked
  out from the files, with "working" estimated from the build values.
- The main grid is the static grid with the most blocks, else the grid with the most blocks. Blocks are counted as in
  the file, and on a tie the first grid counts. What the game calls the main grid for `UseOnlyWorldMatrix` is simply the
  one with the most blocks.
- Of several Remote Controls it takes the main one, else the first in the file. 4 of the 208 old prefabs hold more than
  one, and none of them has a main one.

What else matters in the code:

- Only the rotation is taken from the block or grid, not its position.
- A saved matrix that is no rotation counts as upright. A block whose forward and up lie on one axis counts as not
  turned.
- Where a written `Up` and `Forward` are not quite square, up stays and forward gives way, as up decides what the bottom
  is.
- The pivot is the bottom centre, as Hendrik decided. The box is computed in the turned frame first, and then the origin
  is moved to the pivot. A `Footprint` is read from the default pivot and moves the pivot to its own bottom centre.
  `Pivot` is added last.
- Each grid spawns at `GridMeasure.ToPiece` times the planned world matrix. `ToPiece` is the saved matrix of the grid
  times the inverse of the frame.

By the game's rule, a script over the files found that 21 of the 208 old prefabs are turned by a cockpit and 187 by a
Remote Control. All of them hold a Remote Control. By an approximate count the up of that block is the up of its grid in
about 158. It differs in about 50: Flatliner cars, highways, dumpsters, some industrial towers and rail ballast.

### How the game places its own structures

Read in `MyPlanetaryEncountersGenerator` (`SpaceEngineers.Game.SessionComponents`) and `MyPlanetSurfacePlacement`
(`Sandbox.Game.Entities.Planet`). The trading stations in `MyStationCellGenerator` use the same option.

- With `SpawningOptions.UseOnlyWorldMatrix` each grid's new matrix is
  `savedMatrix * Invert(mainGridSavedMatrix) * worldMatrix`. The main grid is the one with the most blocks. So its own
  axes become the frame, and its origin (cell 0,0,0) sits on the point on the ground. No marker block is needed, and the
  saved tilt cancels out. The engine does the same for a prefab without a cockpit, Remote Control or flight block.
- The footprint is the union of each grid's `CalculateBoundingBox()` (`MyCubeGridExtensions`: block cells from `Min`,
  the definition's `Size` and the orientation, in the grid's own metres). The game doesn't turn subgrids into the frame
  of the main grid first. That is only right for prefabs of one grid.
- How the game checks the slope and the free space with this box stands in the [notes on planning](planning.md).

## Measuring a prefab

`PieceMeasurer` works out the frame, the footprint and the boxes of each structure once, at load. It is pure maths over
what `GameData` copies from the builders.

### Boxes

- `Sandbox.MyCubeGridExtensions.CalculateBoundingBox` is **not** whitelisted. `GridBoxes` has the same maths, in the
  grid's own metres: `min = Min * cell - cell / 2` and `max = min + size as turned * cell`, with a cell of 2.5 m for a
  large and 0.5 m for a small grid.
- **Every block's own eight corners are used,** turned by the grid's saved matrix and then into the frame. The corners
  of the grid's box would reach further than the blocks do wherever a subgrid is tilted. On the example prefabs that was
  up to 3.3 m on one side of the tower crane, and it put the pivot up to 1.9 m off the middle of the blocks (measured on
  an earlier state). A grid's lowest point is taken from its blocks in the same way.
- For the pivot alone a wheel counts as a cylinder, so that how far it is turned doesn't move the pivot. The boxes keep
  its corners. The [design](../Design.md#42-definition-types) has the rule.
- A block without a definition, or of the wrong cube size for its grid, is not in the live grid at all. It is left out
  of every measure.

### What the prefab file says

Read in the game's code:

- **Links.** A base block (`MyObjectBuilder_MechanicalConnectionBlock`: the stators of rotors, advanced rotors and
  hinges, piston bases and wheel suspensions) holds `TopBlockId`, the `EntityId` of its top block on the other grid.
  Older files have `MotorBase.RotorEntityId`, which wins when both are set. 0 means no link. Connectors, merge blocks
  and landing gear are separate fields and don't count as links here.
- **Locked landing gear is common.** The three train cars on Rail Bridge 1A stand on theirs and have no parent. A prefab
  like that has several candidates for the base of `ForceStatic`. That is an error by decision. The base grid is made a
  station in the prefab file instead.
- **Owners.** A block gets an owner if its definition has a `Computer` component, or if its model has an "ownership"
  detector. The second can't be read from definitions and is not counted (`GridMeasure.Ownable`).
- `IsStatic` of a grid is taken as written, also for a small grid, which is an error at load.
- `PositionAndOrientation` may be null, which means the identity.
- `GetPrefabDefinition` and `GetContainerTypeDefinition` return null for an unknown name.
- `MyObjectBuilderType.TryParse` takes both `CargoContainer` and `MyObjectBuilder_CargoContainer`.
- The custom name of a block is `MyObjectBuilder_TerminalBlock.CustomName`, null when unset.
- Reading one prefab loads its whole file, so a file with several prefabs loads all of them.
- **Working or not** is what the game says of a builder:
  `new MyComponentStack(definition, IntegrityPercent, BuildPercent).IsFunctional`.

### Tolerances of the warnings

- Two blocks that could give the facing disagree when their forward or their up is more than 0.5° apart
  (`OrientationPick.SameWithinDegrees`).
- A dynamic grid of a static structure, small or large, is below the ground when it reaches more than 0.05 m under it
  (`ContentValidator.DynamicGridInGround`).

### Checking the measures

- The measures of the example prefabs are recorded in `mods/ScrapyardTests/Expected/PrefabMeasures.txt`. The in-game
  case `example-prefabs-measured` compares them with the real prefabs. Check a changed line by hand against the prefab
  before it is copied over.
- `tools/Check-PrefabBoxes.py` works out the box of a prefab with one grid from the files alone and shares no code with
  the engine. It always takes the first Remote Control and knows nothing of the content files. So its box is not the
  engine's where a cockpit gives the facing, or where the structure states a `Yaw`, `Up`, `Pivot` or `Footprint`.

## How the old mods placed a prefab

**The engine does not reproduce how MES or the game's `SpawnPrefab` placed things,** as Hendrik decided. It has its own
simple rules, and old content is converted once. What follows is what such a conversion needs. It was read in MES
(`Spawning/PrefabSpawner.cs`, `PrefabContainer.cs`, `PathPlacements.cs`, `BehaviorSpawnHelper.cs`, `Manipulation/*`), in
LiteNPCSpawner (`SpawnManager.cs`, `Profiles/SpawnGroup.cs`, `Manipulations.cs`, `BehaviorManager.cs`) and in the game's
`MyPrefabManager`.

- **Position.** `CreateGridsFromPrefab` puts the centre of the prefab's bounding sphere, in the saved frame, on the
  spawn point. Then all grids are turned about the [block that gives the
  facing](#which-block-the-game-takes-the-facing-from), until it matches the wanted forward and up. LiteNPCSpawner
  undoes the first step itself ("Counter the built-in spawning adjustment").
- MES adds the `Position` of the spawn group in the frame of the spawn matrix. So an old `Position.Y` is relative to
  that placement, and not a height over the ground.
- MES sets `RotateFirstCockpitToForward` by default (`SpawnConditionsProfile`), which becomes
  `SpawningOptions.RotateFirstCockpitTowardsDirection`. The old content never changed it.
- **Relative offsets are in the frame of the parent's Remote Control.** With `UseRelativeSpawnPosition`, MES takes
  `Vector3D.Transform(RelativeSpawnOffset, RemoteControl.WorldMatrix)` and takes forward and up from the same block. A
  pinned `Offset` of the engine counts from the pivot, the bottom centre. So an old offset can't be copied.
- **Odds.** Both mods use `Random.Next(min, max)`, which never gives its maximum, for "min to max blocks", and
  `Next(101) > chance` for percentages. So their real odds are a little off from what the content says. All ranges of
  the engine include both ends (`IntRange.Roll`).
- **Editing prefabs.** LiteNPCSpawner edits `prefabDef.CubeGrids` in place and relies on `Unload()` to discard it. MES
  clones into 30 placeholder prefabs and initialises them again. Never edit the builders of the definition. Clone first,
  always, as `PieceBuilder` does.

## Left on purpose

- **An unknown planet in `Conditions` gives no warning,** as Hendrik decided. A mistyped name can't be told from a
  planet mod that isn't loaded. Content that names several such mods would warn in every world without them.
- **Four warnings at load that were proposed are not built,** as Hendrik decided on 26 December 2026. They are for
  things that load well and then never work or work badly:
  - a `MaxSlope` of 30° or more, where planets add surface detail that the planner doesn't see,
  - a scattered slot whose spacing to its parent is over its largest `Distance`, so that it can never be placed,
  - a scattered slot under a piece that is pinned inside a building, which can never be placed either,
  - a required slot written after optional ones that can take its room.

  None would have found anything in the converted content. A mistake of this kind shows in the step `themes` of the
  content check, as a slot that finds no room. What the converted content did need was built instead: the warning about
  a large dynamic grid of a static structure in the ground. Warehouse #01, #02 and #02b have one. They stay so, as no
  block was lost.
- **`RootName` keeps its slow case,** as [content files come with a mod](#how-a-load-runs).
- **The "ownership" detector of a model is not counted** in what can have an owner, as definitions don't say it.
- **The main grid can be one that processing empties.** It then still gives the axes, though it isn't created. No prefab
  of the old mod is like that.
