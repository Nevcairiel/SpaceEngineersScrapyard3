# Phase 3: Content Model Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The example mod's content files load into a registry of structures, pools, themes,
profiles, loot, datapad and processing rule sets; every mistake the loader can see without game
data is reported, and every such rule has a unit test.

**Architecture:** Content XML is read by the game's own serializer into plain "XML classes"
whose attributes are all text. Pure engine code then parses the text into definitions, merges
the mods (ids, extensions), fills in profiles and defaults, and validates. The game is touched
in two small adapters only: reading a file from a mod, and turning XML text into an XML class.
Unit tests use the same .NET `XmlSerializer` the game uses.

**Tech Stack:** C# 6, `System.Xml.Serialization` attributes, `Regex`; xUnit on net48;
`MyAPIGateway.Utilities.SerializeFromXML<T>`, `ReadFileInModLocation`, `FileExistsInModLocation`,
`MyAPIGateway.Session.Mods`.

**Spec:** `docs/Scrapyard-Reimplementation-Design.md` §4.1 to §4.4 (and §13a for the split).
Notes: `docs/Scrapyard-Implementation-Notes.md`, *Content discovery and loading* and *XML
schema*. Roadmap: `docs/plans/2026-12-09-roadmap.md`.

## Global Constraints

- Mod script code is C# 6 and must pass the MDK whitelist analyzer (no warnings in the build).
- Everything under `Scrapyard/Engine` imports only `System…`, `VRageMath…` and
  `Scrapyard.Engine…` (checked by `EngineIsPureTests`). Game calls live in `Scrapyard/Game`.
- No own wrappers for what .NET or the game provides.
- Files are written with LF line endings and follow `.editorconfig`.
- The loader never silently falls back to a default when a value is wrong (design §4.1).
- Every message names the mod, the file, the kind and id of the item, the setting that is
  wrong and what was expected (design §4.1).
- Numbers in content are read with the invariant culture (`.` as decimal point).
- Each task stops for Hendrik's review. Commit only after approval, on `master`, without
  attribution lines.
- Verification command for every task: `powershell -File tools\Run-Tests.ps1` ends with
  `RESULT: passed`. Unit tests only: `dotnet test Scrapyard.sln`.

## What is already known

- The mod whitelist (`SpaceEngineers.Game.MySpaceGameDefaultIlChecker`) allows the
  `System.Xml.Serialization` attributes but not `XmlSerializer`, `XmlReader`, `XDocument`,
  `XmlNode` or `XmlAttribute`. `Regex`, `TextReader` and `StringBuilder` are allowed.
- `SerializeFromXML<T>(string)` is `new XmlSerializer(typeof(T)).Deserialize(XmlReader)`. It
  returns `default(T)` for an empty text, throws `InvalidOperationException` ("There is an
  error in XML document (line, column)") on bad XML, and ignores unknown names.
- `ReadFileInModLocation` and `FileExistsInModLocation` refuse paths under `Data\Scripts` and
  paths that leave the mod's folder.
- Decided with Hendrik: use the game's serializer, not an own XML reader. Unknown names are
  found by a separate scan of the file text.

## Scope

In this phase: everything in design §4.1 to §4.3 that needs no game data.

Left to later phases, each with the rule it needs:

| Left out | Phase |
|---|---|
| Does a prefab, container type or block type exist; everything under *Structures* and *Grids and ground* that needs the prefab's grids; "pinned slot can place a static structure"; "pinned offset far outside the parent's footprint"; "loot rule whose block types occur in no structure" | 4 |
| Does the `Owner` faction exist (§6.3) | 6 |
| `Signal` on themes and defaults | 10 |
| `Settings` in the manifest; the admin's error summary in chat; the "show" command; content reload | 11 |
| The editor grammar (XSD), a builder option in §4.2 | 11 |

`<Signal>` and `<Settings>` are accepted and ignored with a warning until their phase (see
"A mistake inside a definition").

## Schema decisions (the design leaves these to the builder)

- **Roots:** `ScrapyardManifest` (attributes `SchemaVersion`, `Id`) and `ScrapyardContent`.
  Both may hold `Structure`, `Pool`, `Theme`, `LootRules`, `DatapadSet`, `ProcessingRules`,
  `StructureProfile` and `SlotProfile`. Only the manifest may hold `File` and `Defaults`.
- **`SchemaVersion`** must be `1`; anything else disables the mod's content with an error.
- **Mod `Id`:** letters, digits, `_` and `-`. Two mods with the same `Id`: the later one is
  skipped with an error.
- **Other ids** may contain anything but `/` and `,` and are compared exactly (case matters),
  as the game compares subtype ids. Leading and trailing spaces are an error.
- **Ids are local to their mod** (decided by Hendrik after the fifth review; design §4.1).
  A definition's own `Id` has no `/`. A reference (`Ref`, `Loot`, an item of `Processing`,
  `<Datapads From>`, `Profile`) is an id, which means this mod's definition, or
  `ModId/Id` for another mod's. Two mods may use the same id; structures and pools share
  their ids within a mod only.
- **Extending:** `<Pool Id="ModId/Sheds" Mode="Extend">` and `<Theme Id="ModId/Farm" Mode="Extend">`;
  without a mod id the target is the mod's own. `Extend` is the only `Mode`; without one
  the element is a definition of its own. An extending pool may only hold `Entry`, plus a
  `Profile` for its own inline entries; an extending theme only `Slot`. Any other setting
  on it is an error.
- **Keys:** the registry holds every definition under its key `ModId/Id` (`Def.Key`;
  `Def.Id` stays the id as written), and every reference in a loaded definition is a key.
  `DefinitionBuilder` turns the written references into keys: a name is completed with the mod
  it is written in, which for a value taken from a profile is the profile's mod. Messages
  show a key the way the reading mod's author writes it (`ContentIds.Shown`).
- **`Processing`** is a comma-separated list of processing rule set ids; **`Loot`** is one id.
  An empty text (`Processing=""`, `Loot=""`) means "none here".
- **Conditions:** `<Conditions>` holds at most one `<Atmosphere>Required|Forbidden|Any</Atmosphere>`
  and at most one `<Planets Allowed="EarthLike, Mars" Blocked="Pertam" />`. An empty
  `<Conditions />` means "no conditions here" and replaces inherited ones.
- **Footprint override:** `<Footprint><Min x="" y="" z="" /><Max x="" y="" z="" /></Footprint>`.
- **Vectors** (`Offset`, `Forward`, `Up`, `Pivot`, `Min`, `Max`): attributes `x`, `y`, `z`, all
  three required. Exception (decided with Hendrik): `y` may be left out on the `Offset` of a
  `Pinned` with `OnGround="true"` and of a `Line`, where only x and z are used. A `y` written
  there is accepted and ignored, so output of the measure command still pastes in.
- **Booleans:** `true` or `false`, lower case.
- **Slot placement:** child element `Scatter`, `Pinned` or `Line`, as in design §4.4. The ring
  of a scatter or a line is one attribute, `Distance="5-10"` (decided with Hendrik; it
  replaces `MinDistance` and `MaxDistance`).
- **Slot content:** attribute `Ref`, or `Entry` child elements; both or neither is an error.
- **Processing rule:** `<RemoveBlocks Name="" Type="" Subtype="" />`, at least one of the three.
- **Engine built-in defaults:** `MaxSlope` 10 degrees and `MaxHeightVariation` 3 m (set by
  Hendrik); `GroundOffset` 0, `Loot` none, `Processing` none, conditions none. There is no built-in
  `Owner`: a theme needs one of its own or the mod default's.

## A mistake inside a definition (decided with Hendrik)

- A definition's own setting written wrongly (a pool's `NothingWeight`, a theme's `Weight`, a
  structure's `Up`) rejects that definition.
- A single pool entry or slot written wrongly is left out with an error, and the rest of the
  definition is used.
- A theme is rejected when the part it can't do without is the wrong one: its anchor, or a
  slot that is `Required` (its own or its profile's; decided in task 8, when profiles are
  known). The same holds for a structure and its `Required` slots. A `Required` that can't
  be read, or a slot profile that can't be found (it may have said `Required`), counts as
  `Required`.
- A name the schema doesn't have (a mistyped attribute or element) counts like a wrong value
  of whatever it is written in: the entry, the slot or the definition is left out. It is
  never used with the default in place of what the author meant. A name written directly in
  the file's root belongs to no definition and is only reported, except in the manifest of
  a mod that has no `<Defaults>` (next point). The message ends with what is left out: the
  entry, the slot, the rule, the datapad, the file, the whole processing rule set, or the
  definition. (Decided after the phase review.)
- A mod whose `<Defaults>` have an error (a wrong value or an unknown name) is not used at
  all: the defaults reach nearly everything in it. Each mistake has its error, and one more
  says that the mod is left out. The same holds when an element directly in the manifest is
  not read (an unknown name such as `<Default>`, or an `xmlns` of its own) and the mod has
  no `<Defaults>`: that element may have been them. (Decided after the phase review.)
- An extension can only cost itself, never what it extends (decided with Hendrik):
  - A `Required` slot of a `<Theme Mode="Extend">` that can't be used costs that one
    extension element, not the theme.
  - An entry an extension adds to a pool that closes a reference cycle, or that leads a
    theme's anchor to a pool with a `NothingWeight`, is left out with an error at the
    extending mod. The pool and the theme stay.
- Loot is not worth losing a piece over (decided with Hendrik). A `Loot` that names a set
  that isn't there (mistyped, with an error of its own, or in a mod that isn't loaded) is one
  error where the name is written (on the item, or at the profile or the Defaults it is
  taken from); what takes it stays in use and has no loot. The same will
  hold for a game item a loot rule names that the game doesn't have (checked in a later
  phase): the rule is skipped, the piece keeps the rest. A `Processing` that names a missing
  set does cost the structure: without it the piece would spawn with blocks the author meant
  to take out. It too is reported once where the name is written.
- Text written in an element that takes none counts like a name the schema doesn't have.
- Two definitions of one kind with one id in a mod are both left out, also when one of them
  has another error: which of the two the author meant can't be told.
- A structure written in a pool or slot entry is defined even when the entry is wrong. When
  the structure itself is rejected, for whatever reason, its entry is left out with it; it
  never becomes a reference to a structure of that id from another mod. It is also defined
  when what the entry is written in has no usable id and is not read. An unknown name in
  the entry's `<Conditions>` costs the entry only, like a wrong value there.
- A reference without a mod id never means another mod's definition. When the mod's own
  definition is not there or not used, the reference leads nowhere and is handled like a
  reference to something missing; the message says so when another loaded mod has a
  definition of that id, and how to name it.
- A reference into a mod that is not loaded, or whose content is left out, says that and
  is otherwise handled like a reference to something missing.
- A wrong loot rule, `<Datapads>` or datapad is left out on its own (it's just loot). A wrong
  `<RemoveBlocks>` rule rejects its whole processing rule set: a set that has lost a rule
  would leave blocks in a piece that are meant to go.
- A mistyped `Required` on a slot is an unknown name like any other: the slot is left out and
  its owner stays. Only an unreadable value of `Required`, or a slot profile that can't be
  found, counts as `Required`.
- An owner is always needed: `Owner=""` is an error, unlike `Loot=""` and `Processing=""`,
  and so is a theme with no `Owner` of its own in a mod without a default one.
- `<Signal>` (design §8a, built in phase 10) on a theme and in `<Defaults>`, and `<Settings>`
  (phase 11) in the manifest, are accepted and ignored with a warning, whatever they hold,
  so that content written to the design loads.
- An attribute that is needed and seems to be missing, on an element with an unknown
  attribute, is not reported a second time ("needs a Ref"): it is probably there under the
  wrong name.
- A definition without a usable id is pointed at by its place ("`<Pool>` number 2 of this
  file").
- An anchor's `Count` can't start at 0.
- A wrong reference among the entries written in a slot is an error at the slot's owner
  ("slot 2: entry 'X' is dropped"), like one in a named pool.
- "Nothing refers to this" warnings are not given for a mod that has an error, at any step,
  or an extension that found nothing to extend: what went wrong may be what referred to it.
  They are the last messages of a load.
- An entry dropped because the structure it names is not used is reported to the mod that
  wrote the entry, unless that mod's own error has already said so.
- A slot value that can't have any effect is a warning, and the slot stays in use: a `Count`
  or `Chance` of 0, `Required` on an anchor.
- `Mode="Extend"` defines nothing, so a mod may write several extensions for one id, also
  next to its own definition of it.

## File structure

All paths below `mods/ScrapyardCore/Data/Scripts/Scrapyard/`.

| File | Responsibility |
|---|---|
| `Engine/Content/ContentMessage.cs` | One load message: severity, mod, file, line, kind, id, text. `ContentLog` collects them |
| `Engine/Content/IContentFiles.cs` | What the loader needs from outside: mods in load order, file exists, read file, XML text to class |
| `Engine/Content/Xml/*.cs` | The XML classes. One file per root or definition kind; no logic |
| `Engine/Content/Xml/KnownNames.cs` | Table: element name → its attributes and child elements |
| `Engine/Content/UnknownNameScan.cs` | Finds element and attribute names that are not in the table |
| `Engine/Content/ContentFileReader.cs` | One mod: manifest, listed files → XML classes plus messages |
| `Engine/Content/ValueParser.cs` | Text → number, chance, weight, bool, vector, id list, with messages |
| `Engine/Content/Where.cs`, `Kinds.cs` | The place of a message; the kind names used in messages |
| `Engine/Content/Missing.cs` | The one wording for why a named definition is not there |
| `Engine/Content/Definitions/*.cs` | The definitions the rest of the engine uses (below) |
| `Engine/Content/DefinitionBuilder.cs` | One mod's XML classes → that mod's definitions, values still unresolved |
| `Engine/Content/RegistryMerger.cs` | All mods → one set; extensions |
| `Engine/Content/ValueResolver.cs` | Item, profile, pool profile, mod defaults, built-in default |
| `Engine/Content/ContentValidator.cs` | Rules over the merged, resolved content; disabling and its cascade |
| `Engine/Content/ContentRegistry.cs` | The result: lookups by id, the messages, the summary line |
| `Engine/Content/ContentLoader.cs` | Runs the steps above in order |
| `Game/Content/GameContentFiles.cs` | `IContentFiles` on the ModAPI |
| `Game/ScrapyardSession.cs` | Loads the content on the server at session start and logs the messages |

Unit tests: `projects/ScrapyardUnitTests/Content/*Tests.cs`, one file per engine file, with
`FakeContentFiles.cs` (mods and files in memory, `XmlSerializer` for XML).
In-game tests: `mods/ScrapyardTests/Data/Scripts/ScrapyardTests/Tests/Cases/`.

## Definitions

```csharp
namespace Scrapyard.Engine.Content.Definitions
{
    public sealed class StructureDef {
        public string Id, Mod, File, Prefab;
        public float GroundOffset; public bool GroundOffsetIsOwn;   // own = written on the structure itself
        public float MaxSlope, MaxHeightVariation;
        public BoxOverride Footprint;        // null when not set; Min, Max as Vector3
        public Vector3? Up, Forward, Pivot;
        public bool ForceStatic;
        public IList<string> Processing;     // rule set ids, empty for none
        public string Loot;                  // own or profile value only; null = take the theme's
        public IList<SlotDef> Slots;
    }
    public sealed class PoolDef  { public string Id, Mod, File; public float NothingWeight; public IList<PoolEntry> Entries; }
    public sealed class PoolEntry { public string Ref, Mod; public float Weight; public ConditionSet Conditions; }
    public sealed class SlotDef {
        public string Mod; public string Ref;          // a pool or structure id
        public IntRange Count; public float Chance; public bool Required;
        public float Spacing; public ConditionSet Conditions; public Placement Placement;
    }
    public abstract class Placement { }
    public sealed class ScatterPlacement : Placement { public FloatRange Distance; public float? Yaw; public bool FaceParent; }
    public sealed class PinnedPlacement  : Placement { public Vector3 Offset; public Vector3? Forward, Up; public bool OnGround; public float Yaw; }
    public sealed class LinePlacement    : Placement { public FloatRange? Distance; public Vector3? Offset; public float? Yaw; public bool FaceParent; public float Direction; public FloatRange Gap; }
    public sealed class ThemeDef { public string Id, Mod, File; public float Weight; public SlotDef Anchor; public IList<SlotDef> Slots; public ConditionSet Conditions; public string Owner, Loot; }
    public sealed class ConditionSet { public AtmosphereRule Atmosphere; public IList<string> AllowedPlanets, BlockedPlanets; }
    public enum AtmosphereRule { Any, Required, Forbidden }
    public sealed class LootRuleSet { public string Id, Mod, File; public IList<LootRule> Rules; }
    public sealed class LootRule { public string Container; public IList<BlockMatch> Blocks; public IntRange? Count; public float? Fraction; public DatapadDrop Datapads; }
    public sealed class BlockMatch { public string Type, Subtype; }          // Subtype null = every subtype
    public sealed class DatapadDrop { public string From; public float Chance; public IntRange Count; }
    public sealed class DatapadSet { public string Id, Mod, File; public IList<DatapadEntry> Entries; }
    public sealed class DatapadEntry { public string Title, Body; public float Weight; }
    public sealed class ProcessingRuleSet { public string Id, Mod, File; public IList<RemoveBlocksRule> Rules; }
    public sealed class RemoveBlocksRule { public string Name, Type, Subtype; }
}
```

- A slot's inline `Entry` elements become a pool of their own with a generated id
  (`<owner id>/#slot<n>`, and for a theme `<owner id>/#theme-anchor`, `/#theme-slot<n>`,
  `/#theme-extension<n>-slot<k>`; the `/` keeps it apart from written ids and makes it
  impossible to refer to), so a `SlotDef` always has one `Ref`. The pool is kept on its slot
  (`SlotDef.OwnPool`) and reaches the registry only with it; it is never reported as
  unreferenced or by id clash.
- An inline structure becomes a `StructureDef`, and its pool entry a reference to it.
- `Mod` on an entry or slot is the mod that wrote it (it decides whose defaults apply, §4.1).

## Review Focus

Inputs the design implies but states no rule for; each has a test in the task named.

1. A content file that is empty, not XML, or has the wrong root element: one error naming the
   file, the mod's other files still load. (Task 4)
2. A manifest `File` path that is missing, listed twice, points under `Data/Scripts` or out of
   the mod (`..\`): a message per case (a warning for one listed twice, an error otherwise),
   no exception. (Task 4)
3. A decimal comma (`MaxSlope="8,5"`), a number with spaces, an empty attribute where a number
   is expected: an error naming the attribute and the text, never a silent 0. (Task 3)
4. The same id twice in one mod and kind, in two different files: an error naming both files;
   neither is silently dropped in favour of the other without a message. (Task 5)
5. An extension whose target was disabled by validation: skipped with its own message, and the
   extending mod's structures stay defined. (Task 10)

---

### Task 1: Read a content file in the game

Proves the two game calls the phase rests on, before anything is built on them. The test stays.

**Files:**
- Create: `Engine/Content/IContentFiles.cs`, `Engine/Content/Xml/ManifestXml.cs`,
  `Game/Content/GameContentFiles.cs`
- Create: `mods/ScrapyardTests/.../Cases/ContentFilesTest.cs`; modify `GameTestList.cs`
- Modify: `tests/worlds/SYTest/Sandbox_config.sbc` and `Sandbox.sbc` (add the local mod
  `ScrapyardExample` to the mod list, after `ScrapyardTests`; keep the files' line endings)
- Modify: `mods/ScrapyardExample/Scrapyard/Manifest.xml` (add `<File>Scrapyard/Structures.xml</File>`),
  create `mods/ScrapyardExample/Scrapyard/Structures.xml` (`<ScrapyardContent />`)

**Interfaces — produces:**

```csharp
namespace Scrapyard.Engine.Content
{
    public sealed class ContentMod { public string Name; public object Handle; }   // Handle: the game's mod item, opaque to the engine
    public interface IContentFiles
    {
        IList<ContentMod> Mods { get; }                       // load order
        bool Exists(ContentMod mod, string path);
        string Read(ContentMod mod, string path);            // whole text; throws when missing
        T FromXml<T>(string xml);                            // throws InvalidOperationException on bad XML
    }
}
namespace Scrapyard.Engine.Content.Xml
{
    [XmlRoot("ScrapyardManifest")]
    public class ManifestXml { [XmlAttribute] public string SchemaVersion, Id; [XmlElement("File")] public List<string> Files; }
}
```

- [ ] **Step 1:** Write `ContentFilesTest` (`content-files-readable`). It fails unless:
  `GameContentFiles.Mods` contains `ScrapyardTests` before `ScrapyardExample`;
  `Exists(example, "Scrapyard/Manifest.xml")` is true and `Exists(example, "Scrapyard/Nope.xml")`
  false; `FromXml<ManifestXml>(Read(...))` has `Id == "ScrapyardExample"`, `SchemaVersion == "1"`
  and one file `Scrapyard/Structures.xml`; `FromXml<ManifestXml>("<Broken")` throws
  `InvalidOperationException`; a manifest text with an unknown attribute still loads.
- [ ] **Step 2:** Run `tools\Run-Tests.ps1`. Expected: `FAIL` or a compile error for the new case.
- [ ] **Step 3:** Write `GameContentFiles` on `MyAPIGateway.Session.Mods` and
  `MyAPIGateway.Utilities`. `Read` disposes the `TextReader`.
- [ ] **Step 4:** Run `tools\Run-Tests.ps1`. Expected: `PASS content-files-readable`,
  `RESULT: passed`.
- [ ] **Step 5:** Record in the notes what was seen: whether a backslash path works, the mod
  names the server reports, the exception type and text for bad XML.
- [ ] **Step 6:** Stop for review; commit after approval.

If `SerializeFromXML` fails on classes of a mod assembly, stop and report: the phase's
architecture depends on it.

### Task 2: Messages and the unknown-name scan

**Files:** create `Engine/Content/ContentMessage.cs`, `Engine/Content/UnknownNameScan.cs`,
`Engine/Content/Xml/KnownNames.cs`; tests `Content/UnknownNameScanTests.cs`,
`Content/ContentLogTests.cs`.

**Interfaces — produces:**

```csharp
public enum ContentSeverity { Warning, Error }
public sealed class ContentMessage {
    public ContentSeverity Severity; public string Mod, File, Kind, Id, Text; public int Line;   // Line 0 = unknown
    public override string ToString();   // "ERROR Scrapyard: Scrapyard/Themes.xml(12): Theme 'Farm': <text>"
}
public sealed class ContentLog {
    public IList<ContentMessage> Messages { get; }
    public void Error(string mod, string file, string kind, string id, string text, int line = 0);
    public void Warning(string mod, string file, string kind, string id, string text, int line = 0);
    public int ErrorCount { get; } public int WarningCount { get; }
}
public sealed class KnownElement { public string[] Attributes, Children; public bool HasText; }
public static class KnownNames { public static KnownElement Find(string element); }   // null when unknown
public static class UnknownNameScan {
    // Reports each unknown element (once, with everything inside it skipped) and each unknown
    // attribute of a known element, with its line. Never throws on malformed text.
    public static void Run(string xml, string mod, string file, ContentLog log);
}
```

The scan is a `Regex` over tags with a stack of open elements. It skips comments, CDATA, the
XML declaration and `xmlns` attributes. A child is checked against its parent's `Children`.
In this task `KnownNames` holds only what task 1 defined (`ScrapyardManifest`, `File`,
`ScrapyardContent`); task 3 fills it.

- [ ] **Step 1:** Tests, each on a small XML text with a table given to the scan:
  `UnknownAttributeIsReportedWithItsLine` (`<Pool Wieght="5">` on line 3 → one error, line 3,
  text contains `Wieght` and `Pool`); `UnknownElementIsReportedOnce` (its unknown children and
  attributes give no further messages); `KnownElementInTheWrongParentIsReported`;
  `CommentsAndCDataAreIgnored` (a `<Wrong a="1">` inside a comment gives nothing);
  `AttributeValuesMayContainAngleBrackets`; `SingleQuotedAttributesWork`;
  `MalformedTextDoesNotThrow`; `NamesAreCaseSensitive` (`weight` is unknown where `Weight` is
  known); `MessageTextHasModFileKindAndId`.
- [ ] **Step 2:** `dotnet test` — the new tests fail to compile.
- [ ] **Step 3:** Implement. **Step 4:** `dotnet test` passes. **Step 5:** review, commit.

### Task 3: The XML classes, the names table and value parsing

**Files:** create `Engine/Content/Xml/` — `ContentXml.cs` (shared lists; `ManifestXml` derives
from it), `StructureXml.cs`, `PoolXml.cs`, `SlotXml.cs`, `ThemeXml.cs`, `ProfilesXml.cs`
(`DefaultsXml`, `StructureProfileXml`, `SlotProfileXml`), `ConditionsXml.cs`, `LootXml.cs`,
`DatapadXml.cs`, `ProcessingXml.cs`, `VectorXml.cs`; `Engine/Content/ValueParser.cs`; fill
`KnownNames.cs`. Tests: `Content/XmlClassesTests.cs`, `Content/KnownNamesTests.cs`,
`Content/ValueParserTests.cs`, and `Content/FakeContentFiles.cs`.

**Rules for the XML classes:**
- Every attribute is a `string` field, `null` when absent. Nothing is parsed here.
- Element and attribute names are those of design §4.4 and of *Schema decisions* above.
  `StructureXml` serves `Structure` and (as base of `EntryXml`, which adds `Ref` and `Weight`)
  an inline pool entry. `SlotXml` serves `Slot` and `Anchor`.
- `DatapadXml` takes its body with `[XmlText]`.

**Interfaces — produces:**

```csharp
public static class ValueParser {   // each returns false and logs one error naming attribute and text
    public static bool Float(string text, string name, float min, float max, Where at, ContentLog log, out float value);
    public static bool Chance(string text, string name, Where at, ContentLog log, out float value);     // 0..1
    public static bool Weight(string text, string name, Where at, ContentLog log, out float value);     // >= 0
    public static bool Bool(string text, string name, Where at, ContentLog log, out bool value);
    public static bool Count(string text, string name, Where at, ContentLog log, out IntRange value);   // IntRange.TryParse, min >= 0
    public static bool Distance(string text, string name, Where at, ContentLog log, out FloatRange value); // FloatRange.TryParse, min >= 0
    public static bool Vector(VectorXml xml, string name, Where at, ContentLog log, out Vector3 value, bool heightOptional = false);
    public static IList<string> IdList(string text);                                                    // "" → empty list
    public static bool Id(string text, string name, Where at, ContentLog log);                          // no '/', ',', outer spaces, not empty
}
public struct Where { public string Mod, File, Kind, Id; }
```

- [ ] **Step 1:** Tests. `XmlClassesTests.TheDesignExampleLoads`: the five files of design
  §4.4, copied into `projects/ScrapyardUnitTests/Content/Samples/`, deserialize with
  `XmlSerializer`, and spot checks hold (manifest: 4 files, `Defaults.Owner == "SCRAP"`, 2
  structure profiles; hangar: 2 slots, the first `Pinned.Offset.y == "3"`; pool `FarmAnchors`:
  4 entries, the third has `Ref`; theme `Farm`: anchor `Ref == "FarmAnchors"`, 4 slots;
  `BasicLoot`: 3 rules, the second has `Datapads.From == "SettlerStories"`; datapad `Day 41`
  body contains both paragraphs). `UnknownNameScan` over the same files reports nothing.
  `KnownNamesTests.TableMatchesTheClasses`: by reflection from `ManifestXml` and `ContentXml`,
  every element's attributes and children equal the table's, both ways.
  `ValueParserTests`: for each method the accepted forms, and rejected: empty, spaces inside,
  `8,5`, `NaN`, `1e3`, out of range, `True`; `Vector` with a missing `z`; each rejection logs
  exactly one error whose text contains the attribute name and the offending text.
- [ ] **Step 2:** fails. **Step 3:** implement. **Step 4:** `dotnet test` passes, and the
  build has no analyzer warning. **Step 5:** review, commit.

### Task 4: Read one mod's files

**Files:** create `Engine/Content/ContentFileReader.cs`; test `Content/ContentFileReaderTests.cs`.

**Interfaces — consumes** `IContentFiles`, `UnknownNameScan`, the XML classes. **Produces:**

```csharp
public sealed class ModFiles {
    public ContentMod Mod; public string Id;            // the manifest's Id
    public ManifestXml Manifest;
    public IList<KeyValuePair<string, ContentXml>> Files;   // path → content, manifest first (as ContentXml)
}
public static class ContentFileReader {
    public const string ManifestPath = "Scrapyard/Manifest.xml";
    // null when the mod has no manifest (no message) or its manifest can't be used (one error).
    public static ModFiles Read(IContentFiles files, ContentMod mod, ContentLog log);
}
```

- [ ] **Step 1:** Tests: `ModWithoutManifestIsIgnoredSilently`; `ManifestOnlyModLoads`;
  `ListedFilesAreReadInOrder`; `MissingListedFileIsAnErrorAndTheRestLoads`;
  `FileListedTwiceIsReadOnceWithAWarning`; `PathOutOfTheModIsAnError` (`..\x.xml`, and a path
  for which `Exists` is false); `EmptyFileIsAnError`; `BrokenXmlIsAnErrorWithTheSerializersText`;
  `WrongRootElementIsAnError` (a manifest listed as a content file);
  `MissingIdIsAnError`; `BadIdIsAnError` (`My Mod`); `SchemaVersionOtherThan1IsAnError` (also
  missing); `UnknownNamesAreReported`; `ExceptionFromReadIsAnErrorNotACrash`;
  `FileOrDefaultsInAContentFileIsReported` (they are unknown names there).
- [ ] **Steps 2–5:** fail, implement, pass, review and commit.

### Task 5: Structures and pools of one mod

**Files:** create `Engine/Content/Definitions/StructureDef.cs`, `PoolDef.cs`,
`Engine/Content/DefinitionBuilder.cs` (structure and pool part), `ModContent.cs`; test
`Content/StructureAndPoolTests.cs`.

**Interfaces — produces:**

```csharp
public sealed class ModContent {            // one mod, values not yet resolved
    public string Id; public ContentMod Mod;
    public IList<RawStructure> Structures; public IList<RawPool> Pools; /* later tasks add the rest */
}
public sealed class RawStructure { public string Id, File, Profile, PoolProfile; public StructureDef Def; }
public sealed class RawPool { public string Id, File, Profile; public bool Extend; public PoolDef Def; }
public static class DefinitionBuilder { public static ModContent Build(ModFiles files, ContentLog log); }
```

`Def` holds what is parsed at this stage (ids, weights, vectors, flags); settings that can
come from a profile or the defaults stay in `Xml` until task 8.

- [ ] **Step 1:** Tests: `StructureIdDefaultsToThePrefab`; `StructureWithoutPrefabIsAnError`;
  `InlineEntryDefinesAStructureAndReferencesIt`; `InlineEntryRemembersThePoolsProfile`;
  `EntryWithBothRefAndPrefabIsAnError`; `EntryWithNeitherIsAnError`;
  `StructureSettingsOnARefEntryAreAnError`; `SameStructureIdTwiceInOneModIsAnError` (standalone
  and inline, and across two files; the message names both files; both are disabled);
  `SamePoolIdTwiceInOneModIsAnError`; `StructureAndPoolWithTheSameIdIsAnError`;
  `WeightDefaultsTo1`; `NegativeWeightIsAnError`; `RepeatedEntryIsAWarning`; `ExtendPoolWithNothingWeightIsAnError`;
  `UpWithoutForwardIsAnError`; `UpAndForwardNotPerpendicularIsAnError`;
  `ZeroLengthUpIsAnError`; `SlightlyOffLengthVectorsAreNormalisedSilently`;
  `FootprintWithMinAboveMaxIsAnError`; `ForceStaticMustBeABoolean`.
- [ ] **Steps 2–5:** fail, implement, pass, review and commit.

### Task 6: Slots, placements and themes

**Files:** create `Definitions/SlotDef.cs`, `Placement.cs`, `ThemeDef.cs`; extend
`DefinitionBuilder` and `ModContent` (`Themes`, slots on structures); test
`Content/SlotAndThemeTests.cs`.

A slot's placement may come from its profile, so the "exactly one placement" rule and the
checks on the final placement run in task 8. This task parses what the slot itself writes and
checks what can be wrong in it alone.

- [ ] **Step 1:** Tests, one per rule of design §4.1 *Directions and placement* and §4.2:
  `SlotWithRefAndEntriesIsAnError`; `SlotWithNeitherIsAnError`;
  `InlineEntriesBecomeAGeneratedPool`; `TwoPlacementsOnOneSlotIsAnError`;
  `CountDefaultsTo1AndAcceptsARange`; `ChanceOutside0To1IsAnError`;
  `ScatterNeedsADistance`; `DistanceAcceptsANumberOrARange`; `YawWithFaceParentIsAnError`
  (scatter and line); `PinnedNeedsAnOffset`; `GroundAndLineOffsetsMayLeaveOutY`; `PlainPinnedOffsetNeedsY`; `ForwardAndUpWithOnGroundIsAnError`;
  `YawOnAPlainPinnedSlotIsAnError`; `PinnedForwardAndUpAreCheckedLikeAStructures`;
  `LineWithRingAndOffsetIsAnError`; `LineWithNeitherIsAnError`; `GapAcceptsARange`;
  `CountAbove1OnAPinnedSlotIsAnError`; `NegativeSpacingIsAnError`;
  `ThemeWithoutAnchorIsAnError`; `ThemeWithTwoAnchorsIsAnError`;
  `AnchorWithScatterOrPinnedIsAnError`; `AnchorLineWithRingOrOffsetIsAnError`;
  `AnchorLineWithoutRingOrOffsetIsFine`; `AnchorWithYawIsAnError`;
  `AnchorWithChanceBelow1IsAnError`; `AnchorWithCountAbove1AndNoLineIsAnError`;
  `ExtendThemeMayOnlyHoldSlots`; `ThemeWeightDefaultsTo1`.
- [ ] **Steps 2–5:** fail, implement, pass, review and commit.

### Task 7: Conditions, loot, datapads, processing rules, profiles and defaults

**Files:** create `Definitions/ConditionSet.cs`, `LootRuleSet.cs`, `DatapadSet.cs`,
`ProcessingRuleSet.cs`; extend `DefinitionBuilder` and `ModContent` (`LootRuleSets`,
`DatapadSets`, `ProcessingRuleSets`, `StructureProfiles`, `SlotProfiles`, `Defaults`, the
last three kept as XML classes keyed by id); tests `Content/ConditionTests.cs`,
`Content/LootAndDatapadTests.cs`, `Content/ProfileTests.cs`.

**Datapad body:** split into lines; drop empty lines at the start and end; remove the common
leading whitespace of the remaining non-empty lines; join with `\n`. Then placeholders: `{{`
and `}}` become `{` and `}`; any other `{` or `}` is an error for that entry.

- [ ] **Step 1:** Tests: `AtmosphereAcceptsRequiredForbiddenAny` (anything else an error);
  `PlanetListsAreSplitAndTrimmed`; `PlanetAllowedAndBlockedIsAWarning`;
  `EmptyConditionsElementMeansNone`; `RuleWithoutBlockIsAnError`;
  `RuleWithCountAndFractionIsAnError`; `RuleWithNeitherIsAnError`;
  `RuleWithoutContainerIsAnError`; `FractionOutside0To1IsAnError`;
  `BlockWithoutSubtypeMatchesAll` (`Subtype == null`); `BlockWithoutTypeIsAnError`;
  `DatapadDropDefaults` (chance 1, count 1); `DatapadBodyLosesIndentationAndOuterBlankLines`
  (the `Day 41` text of §4.4 gives exactly two paragraphs with one blank line between);
  `DatapadWithoutTitleOrBodyIsLeftOutWithAnError` (the set keeps its other entries);
  `PlaceholderIsAnError` (`{GPS}`); `DoubledBracesBecomeSingle`; `RemoveBlocksNeedsOneOfNameTypeSubtype`;
  `SameProfileIdTwiceIsAnError`; `StructureAndSlotProfileMayShareAnId`;
  `SlotProfileWithTwoPlacementsIsAnError`; `TwoDefaultsElementsIsAnError`;
  `DuplicateIdsPerKindAreErrors` (loot, datapad, processing sets).
- [ ] **Steps 2–5:** fail, implement, pass, review and commit.

### Task 8: Profiles and defaults fill in the values

**Files:** create `Engine/Content/ValueResolver.cs`; test `Content/ValueResolverTests.cs`.

**Interfaces — produces:**

```csharp
public static class ValueResolver {
    // Fills every StructureDef, SlotDef and ThemeDef of this mod. mods: all mods read, this one
    // too, by manifest id (null: content left out), for "ModId/Profile".
    public static void Resolve(ModContent mod, IDictionary<string, ModContent> mods, ContentLog log);
    public static string LootFor(StructureDef structure, ThemeDef theme);   // design §4.2 "Which loot applies"
}
```

Order for each setting: the item, its profile (for an inline entry without one: the pool's),
the mod defaults, the built-in default. `Loot` on a structure stops after the profile.
An item whose profile doesn't exist is disabled with an error (no fallback to defaults).

- [ ] **Step 1:** Tests: `OwnValueBeatsProfileBeatsDefaultsBeatsBuiltIn` (for `MaxSlope`,
  `MaxHeightVariation`, `GroundOffset`, `Processing`); `InlineEntryTakesThePoolsProfile`;
  `InlineEntryWithItsOwnProfileIgnoresThePools`; `RefEntryDoesNotTakeThePoolsProfile`;
  `EmptyProcessingMeansNoneAndStopsTheSearch`; `EmptyLootMeansNone`;
  `ConditionsReplaceAndAreNotCombined`; `ThemeTakesOwnerLootConditionsFromDefaults`;
  `StructureLootIgnoresModDefaults`; `LootForPrefersStructureThenTheme`;
  `SlotTakesPlacementFromItsProfile`; `SlotsOwnPlacementReplacesTheProfiles`;
  `SlotWithNoPlacementFromEitherIsAnError`; `AnchorWithoutPlacementIsFine`;
  `SlotProfileGivesCountChanceSpacingRequired`; `ProfileOfAnotherModIsFound`
  (`Scrapyard/Building`); `UnknownProfileDisablesTheItem`; `UnknownModInProfileRefIsAnError`;
  `GroundOffsetIsOwnOnlyWhenWrittenOnTheStructure`;
  `PlacementChecksRunOnTheFinalPlacement` (a profile's `Pinned` with the slot's `Count="2"` is
  an error).
- [ ] **Steps 2–5:** fail, implement, pass, review and commit.

### Task 9: One registry from all mods

**Files:** create `Engine/Content/RegistryMerger.cs`, `ContentRegistry.cs`; test
`Content/RegistryMergerTests.cs`.

**Interfaces — produces:**

```csharp
public sealed class ContentRegistry {
    public IDictionary<string, StructureDef> Structures { get; }
    public IDictionary<string, PoolDef> Pools { get; }
    public IDictionary<string, ThemeDef> Themes { get; }
    public IDictionary<string, LootRuleSet> LootRuleSets { get; }
    public IDictionary<string, DatapadSet> DatapadSets { get; }
    public IDictionary<string, ProcessingRuleSet> ProcessingRuleSets { get; }
    public ContentLog Log { get; }
    public string Summary { get; }   // "Scrapyard content: 2 mods, 12 structures, 5 pools, 1 theme, … ; 0 errors, 1 warning, 0 disabled"
}
public static class RegistryMerger { public static ContentRegistry Merge(IList<ModContent> modsInLoadOrder, ContentLog log); }
```

Definitions first, under their keys, then extensions in load order. (Written for
replacement as in the first design; changed to mod namespaces after the fifth review, see
"Ids are local to their mod" above.)

- [ ] **Step 1:** Tests: `OneModsDefinitionsAreAllThereUnderTheirKeys`;
  `TwoModsMayUseTheSameId` (each of the six kinds); `AStructureAndAPoolOfTwoModsMayShareAnId`;
  `AReferenceWithoutAModIdMeansTheModsOwn`; `ExtendAppendsEntriesToAPool`;
  `ExtendAppendsSlotsToATheme`; `ExtendedEntriesBelongToTheExtendingMod`;
  `AModMayExtendItsOwnPoolWithoutNamingItself`;
  `ExtendWithoutTargetIsSkippedWithAWarning`;
  `AnExtensionThatLeavesOutTheModIdIsToldWhichModHasThePool`;
  `AnExtensionLoadedBeforeItsTargetStillApplies`;
  `ExtendOfALootRuleSetIsNotPossible` (`Mode` is an unknown attribute there);
  `SummaryCountsWhatLoaded`.
- [ ] **Steps 2–5:** fail, implement, pass, review and commit.

### Task 10: Validation across definitions

**Files:** create `Engine/Content/ContentValidator.cs`; test `Content/ContentValidatorTests.cs`.

**Interfaces — produces:** `public static class ContentValidator { public static void Run(ContentRegistry registry); }`
— removes disabled definitions from the registry and logs why.

Rules (design §4.1), each with the test named after it:
- `MissingPoolOrStructureRefIsDroppedWithAnError` (pool entry, slot, anchor)
- `MissingLootProcessingOrDatapadSetIsAnError` (a structure naming a missing processing set is
  disabled; one naming a missing loot set only has no loot; a loot rule naming a missing
  datapad set loses its `Datapads` only)
- `ReferenceCycleIsAnError` (pool → pool; structure → slot → pool → the same structure); every
  definition on the cycle is disabled
- `PoolWithNoEntryAboveZeroWeightIsDisabled` (also with only `NothingWeight`; checked here and
  not in task 5, because another mod's extension may fill an empty pool); `PoolLeftEmptyIsDisabled`; `ThemeWhoseAnchorIsGoneIsDisabled`;
  `ThemeWhoseRequiredSlotIsGoneIsDisabled`; `OptionalSlotWhoseRefIsGoneIsDroppedAndTheThemeStays`;
  `DisablingCascadesToADependentTheme` (theme → anchor pool → only entry → structure with a
  missing processing set); each message says which definition caused it
- `NothingWeightOnAnAnchorsPoolIsAnError`; `NothingWeightOnAnAnchorLinesPoolIsFine`
- `EntryConditionsThatCanNeverHoldAreAWarning` (theme requires a planet the entry blocks)
- `UnreferencedPoolStructureProfileLootOrDatapadSetIsAWarning`; a structure only reachable from
  an unreferenced pool is reported once, through the pool
- `WarningsNeverDisable`; `ExtensionOfADisabledTargetIsSkipped` (Review Focus 5)
- `SummaryCountsDisabledDefinitions`

- [ ] **Steps 1–5:** tests, fail, implement, pass, review and commit.

### Task 11: The loader, the example content and the core's session

**Files:** create `Engine/Content/ContentLoader.cs`; modify `Game/ScrapyardSession.cs`;
create the example content under `mods/ScrapyardExample/Scrapyard/` (`Manifest.xml`,
`Structures.xml`, `Themes.xml`, `Loot.xml`, `Stories.xml`); create
`mods/ScrapyardTests/.../Cases/ExampleContentTest.cs`; tests `Content/ContentLoaderTests.cs`,
`Content/ExampleContentTests.cs`.

**Interfaces — produces:**
`public static class ContentLoader { public static ContentRegistry Load(IContentFiles files); }`
— never throws; an unexpected exception becomes one error and an empty registry.

**Example content:** the design's §4.4 example with real prefabs of the old mod
(`Reference Addons/SYCoreOld/Data/Prefabs/Planetary`): `(NPC-SY) Silo #01`,
`(NPC-SY) Water Tower #01`, `(NPC-SY) Hangar #01`, `(NPC-SY) Fence #01`, `(NPC-SY) Fence #02`,
`(NPC-SY) Dumpster #01`, `(NPC-SY) Wheelbarrow`. It uses every feature of this phase at least
once: both roots, a listed file, defaults, both profile kinds, inline and referenced entries,
`NothingWeight`, entry conditions, all four placements, an anchor, `Required`, `Spacing`, a
structure override (`Pivot`), loot with `Count`, `Fraction` and datapads, a datapad set, a
processing rule set. The prefab files themselves come in phase 4; nothing checks them yet.

- [ ] **Step 1:** Tests. `ContentLoaderTests`: `NoModsGivesAnEmptyRegistryAndASummary`;
  `ModsWithoutManifestAreSkipped`; `OneBrokenModDoesNotStopTheOthers`;
  `ExceptionInAStepBecomesOneError`. `ExampleContentTests.TheExampleModLoadsWithoutMessages`:
  reads the real files from `mods/ScrapyardExample` through `FakeContentFiles` backed by the
  folder; the log is empty and the registry has theme `Farm`.
  `ExampleContentTests.EveryFeatureIsUsed`: the XML classes of the example hold at least one of
  each placement, `NothingWeight`, `Required`, `Fraction`, `Datapads`.
  In-game `ExampleContentTest` (`example-content-loads`): `ContentLoader.Load(new GameContentFiles())`
  gives no error, theme `Farm` exists, and its anchor pool has 4 entries.
- [ ] **Step 2:** fail. **Step 3:** implement the loader; write the content.
- [ ] **Step 4:** `ScrapyardSession.LoadData`, on the server only: load the content, write
  every message and the summary to the game log, keep the registry in a static property
  `ScrapyardSession.Content` that `UnloadData` clears.
- [ ] **Step 5:** `tools\Run-Tests.ps1` ends with `RESULT: passed`; the game log of the run
  holds the summary line.
- [ ] **Step 6:** Update the notes (*Content discovery and loading*, *XML schema*) with the
  final schema decisions and anything the game did differently. Review, commit.
