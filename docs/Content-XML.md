# Editing Scrapyard content XML

Use [Scrapyard.xsd](../mods/ScrapyardExample/Scrapyard/Scrapyard.xsd)
for both version 1 document roots. The [core copy](../mods/ScrapyardCore/Scrapyard/Scrapyard.xsd)
is identical. The schema covers mod content. World settings and
Space Engineers prefab files have their own formats.

## Connect an editor

Copy the XSD into your mod's `Scrapyard` directory. In your XML
editor, associate it with the manifest and each listed content file.
If the editor supports schema hints, you can instead add these two
attributes to each root. Keep the literal `xsi` prefix. The loader
recognizes that spelling and flags other prefixes as unknown attributes.
Keep content elements in no namespace.

`Scrapyard/Manifest.xml` can list a definitions file like this.

```xml
<ScrapyardManifest Id="Workshop" SchemaVersion="1"
    xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
    xsi:noNamespaceSchemaLocation="Scrapyard.xsd">
  <File>Scrapyard/More.xml</File>
</ScrapyardManifest>
```

In `Scrapyard/More.xml`, use the same schema with the content root.

```xml
<ScrapyardContent xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
    xsi:noNamespaceSchemaLocation="Scrapyard.xsd">
  <Structure Prefab="Bench" />
  <Theme Id="Yard" Owner="SCRAP">
    <Anchor Ref="Bench" />
  </Theme>
</ScrapyardContent>
```

Replace `Bench` and `SCRAP` with a prefab and faction in your game.
The schema path is relative to each XML document. A manifest's
`File` path is relative to the mod root. Never list the XSD in a
`File` element. Existing XML works without hints.

Keep comments outside text elements such as `File` and `Atmosphere`.
A comment interrupting the value can cause the game to reject the file.
To inherit a value, omit the field. Avoid `xsi:nil`. The name scan
ignores it and the XSD rejects it.

## What the editor can check

Check names, case, nesting, unconditional required fields, basic
number and range syntax, colours and choices such as `true` and
`false`. Editors that display XSD documentation can also show
examples, units, inheritance and the consequences of invalid values.
For example, the input range for Chance is zero to one. An anchor
must resolve to one after applying its profile.

The editor also rejects empty identifiers, multiple placements inside
a `SlotProfile` and `FaceParent="true"` directly on an anchor line.
A profile can serve ordinary slots too, so the loader checks that
restriction after selecting the profile.

Keep the loader's diagnostics as the final check. In particular,
XSD 1.0 allows some combinations the loader rejects.

- A reference may name a missing structure, pool or definition in
  another mod. The loader also checks prefabs and measures pieces.
- An `Entry` with `Ref` cannot carry prefab settings. Put them on
  the structure itself. Even `Loot=""` drops a reference entry.
  On an inline prefab, empty `Loot` or `Processing` clears inheritance.
- A non-line anchor must never reach a pool with positive `NothingWeight`
  through entries with positive weight. The theme is rejected, or the
  offending entry is removed if a foreign pool extension introduced
  that path. An anchor line forces a piece on its first draw only.
- `ForceStatic="true"` requires an unambiguous large base grid after
  processing. An unknown block type or subtype warns and matches
  nothing. A missing or empty container definition removes its loot rule.
- A slot can inherit a placement. A pinned offset needs a height
  unless placed on the ground. The effective count and placement
  must work together.
- On a prefab structure or inline entry, `Yaw` is shorthand for
  `Up` and `Forward`. On a `Pinned` slot, `Yaw` requires
  `OnGround="true"`. Otherwise use the two vectors in the parent's
  frame or omit both to follow its axes.
- A range like `5-2` has the right shape but its ends are reversed.
  Check numeric bounds and byte limits in the documentation.
- A container with repeatable and singleton children accepts them
  in any order. The editor may miss a duplicate singleton there.

Conversely, an editor error can identify a value that the game
warns about and ignores, such as a malformed marker colour.

## Inspect a loaded world

After the world loads, use `/sy content` to find the accepted mod and
qualified ID. Run `/sy errors` for rejected definitions, warnings and
invalid values. Both commands require admin access. Paste the result
into an editor. If there are no issues, the command says so in chat.

Read the mod and file under each numbered issue to find the XML to
edit. For example, a warning about an extension for `ScrapyardExample/Clutter`
can come from a different mod. The mod named under the warning tried
to add choices to that pool. If its `<Pool Mode="Extend">` has no
`<Entry>` children, add the missing choices or remove the empty extension.

Use `/sy show theme Farm` to see the resolved theme with all its slots.
Use `/sy show slot theme Farm anchor` for just its anchor. Numbered
slots start at one and follow the surviving slots in the loaded world.
Discarded slots can therefore change the numbers. A structure report
also includes its child slots. Pool reports list weights and conditions.
Quote IDs containing spaces and qualify ambiguous IDs with `Mod/Id`.

The [Station example](../projects/ScrapyardUnitTests/Reports/Expected/Station.txt)
shows why the source matters. Station explicitly sets the same processing
rules as its profile. It also replaces the profile's height variation of
2 m with 3 m. Editing the profile alone will leave both overrides intact.

`Scatter Distance` is clearance between footprints in metres. A maximum
above 10,000 m warns once per declaration, including a declaration in
a slot profile. The loader keeps the value. Check the units if pieces
appear unexpectedly far apart.

## Regenerate after changing the format

From the repository root, with the normal solution prerequisites,
run the following commands. The first writes both copies. The second
reports missing or stale output with a nonzero exit code.

```powershell
dotnet run --project projects/ContentSchema -- --write
dotnet run --project projects/ContentSchema -- --check
```

The live loader builds its name index from the
[catalogue](../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Content/Schema/ContentSchema.cs).
Update the serializer bindings, catalogue and
[loader examples](../projects/ScrapyardUnitTests/Content/SchemaExamples/Scrapyard/Manifest.xml)
together. Define routine values in [Fields](../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Content/Schema/Fields.cs)
and use the same binding in the builder and catalogue. This keeps
the editor's input description and the loader's diagnostics in sync.
Keep checks that depend on inherited values in the resolver. The [generator](../projects/ContentSchema/EditorSchema.cs)
reads these examples and the complete fixtures. Tests compare both
generated files byte for byte and validate the examples through the
loader and XSD. Builds and tests leave the checked-in copies alone.
