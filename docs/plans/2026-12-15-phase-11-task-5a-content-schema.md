# Phase 11 Task 5a — Content schema metadata and editor XSD

**Original plan reviewed by Astra, 2026-12-15.** Start at `e4955ce`. Hendrik requested
the editor schema during planning and assigned independent reviews to
Astra until further notice. See the [phase contract](2026-12-14-phase-11-authoring-and-settings.md#task-5a--content-schema-metadata),
[design §4.2](../Scrapyard-Reimplementation-Design.md) and
[handoff](2026-12-14-phase-10-handoff.md#working-agreement).

## Outcome

An author can associate one local XSD with either version 1 document,
get descriptions and completion in a schema-aware editor and catch
structural mistakes before loading a world. Task 6 can query the same
facts by XML context. Phase 13 can enumerate them without a game session.
The loader uses the same structural and value rules as the catalogue.
Content still goes through the existing reader, resolver and validators.
Keep acceptance, ordering, qualification, diagnostics and the registry
unchanged. No version bump, in-game XSD validation, world settings
schema, chat changes, wiki generator, Workshop update or player run.

## 1. Inventory and contract

Paths under `Engine/Content` are relative to the
[core](../../mods/ScrapyardCore/Data/Scripts/Scrapyard).
The baseline is 3266 unit tests, 41 Torch cases (35 + 6) and 159 core
files. Count schema facts by case-sensitive XML name. The two roots
and their descendants account for 35 distinct names, 115 attribute
uses by owning element, 63 parent-child pairs (28 repeatable) and three text holders
(`File`, `Atmosphere`, `Datapad`). With both root contexts and the
63 immediate parent contexts there are 225 attribute uses. Compute
coverage from the declarations so the counts can change with the format.

- Derive the live name scan's `Xml/KnownNames.cs` index from
  `ContentSchema` as described in the amendment below. Keep `Find`
  and enumeration of its keys. Build once when first used.
- Provide stable enumeration and exact lookup by (parent, element),
  with a distinct root context, then by attribute or text. Return no
  match for unknown or mis-cased paths. Join structural facts to
  their descriptions. Share common rules across
  contexts and give explicit overrides for different meanings. Model
  recursion as links so `Slot/Entry/Slot` does not expand forever.
  Keep the data read-only to callers, deterministic across cultures
  and free of game objects, reflection, file access and session state.
  C# 6 in core. Reflection and XML schema APIs stay outside it.
- Give elements, attributes and text a short purpose, form or type,
  presence (required, optional, conditional, forbidden or ineffective),
  allowed values or constraints, units where relevant, omission
  behaviour, inheritance order, example and effect of invalid input.
  Include repeatability, permitted child links and any conditional
  cardinality. Distinguish parse errors, lost definitions or entries,
  field fallback and harmless warnings. Record dependencies on a mode
  or resolved profile. Keep names, presence, repetition, type, choices
  and reusable limits separate from explanation and editor formatting.
- Reuse constants such as the schema version, built-in slope and
  variation, signal label byte limit and direction tolerances.
  Where needed, expose a constant internally or factor an existing
  literal into one shared constant without changing its value or type.
  Keep typed readers and share the rules they apply. Use invariant formatting.
  The catalogue describes what happens when a field is omitted.
  `ValueOrigins` records what supplied a loaded value. Check mappings
  including `Signal.Label`, `DefaultLoot` and the slot's `Placement`.

## 2. Author the facts and examples

Check each group against the XML classes, `UnknownNameScan`,
`ContentFileReader`, `ValueParser`, the builders and validators,
`SlotRules`, `RegistryMerger` and `ValueResolver`. Cover these cases.

- Both roots, version and mod ID, relative file paths and ordering,
  duplicate IDs, defaults, profiles, references and qualification.
  A manifest `Settings` block remains an error outside the schema.
- Structure versus inline prefab and reference entries, pool profiles,
  normal definitions versus `Mode="Extend"`, slots under themes,
  structures and inline entries, and conditions at each level.
  Include what an invalid required slot does to its owner.
- Placement combinations, profile inheritance, vectors and frames,
  footprint, count and distance ranges, spacing and yaw. An anchor
  forbids `Scatter` and `Pinned`, permits a restricted `Line` and
  warns for explicit `Required`. A slot profile can be used in either
  context. Record restrictions checked after resolution separately.
  Include rules that depend on the enclosing element's own context.
  For instance an anchor line forbids an offset and accepts an explicit
  `FaceParent="false"`. Other lines use the horizontal part of the offset.
  A pinned offset requires y unless `OnGround="true"`.
- Signal fields under defaults and themes, including independent
  fallback. Loot selectors, count versus fraction, datapad text,
  weights and drops, processing selectors and empty overrides.

Use the existing `ScrapyardUnitTests/Content/Complete` files and
small companion examples in the test project. Give each fact a
concrete example linked to a parsed XML occurrence in a valid document
by context and value, or a separately labelled negative example when
prohibited or ineffective. A shared element example may illustrate
several attributes. Keep examples accessible offline by stable keys.
Preserve the existing `Complete/Expected.txt` snapshot and its inputs.
Extend the fixture checks with separate inputs where contexts are
missing. Use `ContentLoader.Load` with real XML deserialization,
supplied mod files and fake game definitions. A fragment passing an
XML parser alone does not count. Check diagnostics and registry effects
for negative examples separately from the clean examples.

## 3. Generate an editor schema

Add a net48 console project under `projects/ContentSchema` to the
solution. Reference the checked core. Link the same renderer source
into the unit tests, which compile against the test mod's copy of the
core. Keep the tool outside mod scripts. Provide explicit write and
check modes from the repository root. Check mode must fail for missing
or stale output and never write. Builds and tests never update tracked files.

- Generate the same self-contained XSD 1.0 at
  `mods/ScrapyardCore/Scrapyard/Scrapyard.xsd` and
  `mods/ScrapyardExample/Scrapyard/Scrapyard.xsd`. No target namespace,
  includes, external references, timestamps or machine paths. Use UTF-8
  without BOM, LF and deterministic ordering. Protect XSD line endings
  in `.gitattributes`. Leave existing content XML unchanged. Document
  editor association and optional relative
  `xsi:noNamespaceSchemaLocation="Scrapyard.xsd"` with its namespace
  declaration. Test both hinted roots through the real loader.
- Declare only the two document roots globally. Use named types and
  local child declarations for recursion and parent-specific semantics.
  Derive allowed names, types, required attributes and annotations
  from the catalogue. Give editor users the meaning, unit, omission
  rule, constraints and examples in `xs:documentation`. Never insert
  XSD defaults or fixed values that could change inheritance.
- Preserve arbitrary child order. Use `xs:all` for singleton-only
  groups and an unordered repeated choice for mixed multiplicities.
  Enforce simple cardinality for a sole repeated child where possible.
  Exclude forbidden anchor placements. Keep warning-only `Required`
  visible with its warning. Supply exact enums such as lowercase
  booleans and extension mode, version 1 and the colour syntax.
  `Atmosphere` trims its text before comparing choices. Accept the
  same whitespace, including Unicode spaces, or leave its choices
  in the annotations if strict enumeration would reject legal input.
  Restrict numeric values only where the loader's legal forms
  all fit. Use strings plus precise annotations for complex ranges and
  references where an approximation could reject valid files.
- State the limits explicitly. In mixed groups XSD 1.0 may miss a
  duplicate singleton. Conditional alternatives, inheritance,
  cross-mod references, prefab existence, order within a range, byte
  limits and game checks remain loader responsibilities. The editor
  can flag typos or invalid values the loader tolerates with warnings.
  No XSD rule is allowed to reject a clean supported example.

## 4. Amendment — share validation with the live loader

Hendrik held the result commits after the first implementation and
asked to unify validation with the metadata. The first reviewed result
is the compatibility baseline, still uncommitted on top of `e06957e`.
Keep its 3296 passing unit tests, 41 Torch cases, editor examples and
complete fixture. The earlier acceptance of a reference-only catalogue
is superseded. Only this plan amendment precedes the revised code.
Astra approved the amendment on 2026-12-15. The checks below include
the conversion, inheritance and damaged-content cases raised in review.

### One structural declaration

- Declare each parent-child relationship and repeatability in the
  catalogue alongside its description. Keep both roots distinct.
  Derive children by immediate parent name. Do not expand recursive
  slots or consult `KnownNames` while building `ContentSchema`.
- Replace the second hand-maintained `KnownNames.Build` table with a
  projection into the existing scan shape. Preserve its exact names,
  text support and multiplicities for all 35 names. XML DTOs remain
  the serializer bindings, independently compared by reflection.
  Assert identical structural shape across uses of the same XML name.
  Keep restricted syntax visible to the scanner. In particular,
  `Anchor/Scatter` is a recognized placement with a semantic error.
  The editor may exclude it. Do not turn it into an unknown name.
- Accept the one-time cost of constructing the fixed schema on first
  content scan. No per-document schema construction, reflection,
  per-value searches through the description list or separate XML
  validation pass. No XSD or fixture reads in the game. Keep the
  scan's existing handling of namespaces, duplicates, paths and
  unknown names, including the dedicated manifest Settings error.

### Shared value rules

Use small named, immutable rule definitions under `Engine/Content/Schema`.
Reference the same rules in the catalogue and in typed parsing code.
Keep the field's location, documentation and context-specific
constraints separate from its reusable input rule. A rule holds the
kind, allowed choices, bounds and simple presence or blank policy
where applicable. It can expose a typed operation or be passed to
one. Avoid reflection, parsing documentation strings, generic object
assignment and a second interpreter for the entire content format.

| Area | Single source and consumers |
| --- | --- |
| Numeric values | Give plain signed numbers, nonnegative spacing and variation, slope, angle, probability and weight shared parser bounds. Route the current builders and `ValueParser` helpers through them. Keep float conversion, double comparisons, diagnostic formatting and inclusive endpoints. Use existing integer and distance range readers. |
| Discrete choices | Use one spelling and mapping for booleans, version, extension mode and atmosphere in the readers and XSD choices. Keep whitespace rules per field. Reuse the boolean parse for the warning-only Signal.Enabled path. |
| Identifiers and strings | Share mod ID syntax, existing local ID and reference checks, label and colour rules, and datapad limits with catalogue consumers. Keep empty Loot and Processing overrides distinct from absence. Preserve byte versus UTF-16 limits. |
| Required inputs | Use shared required rules for the manifest, named definition IDs, file text, structure prefab, scatter distance, coordinates, container and block type, datapad source, title and body, and required child shapes such as pinned offset, footprint corners and rule blocks. Preserve missing, empty, whitespace and mistyped distinctions at each caller. Never add duplicate error messages. |
| Omission and source | Share typed scalar defaults for slope, variation, ground offset, count, chance, spacing, Required, weights and signal settings with the relevant declarations and fallback descriptions. Reuse existing defaults where available. Keep `ValueOrigins.Pick` and its source ordering authoritative. Test the documented chains against actual values and origins. |

Keep parsing and reporting separate. For example, invalid booleans
are errors on ordinary fields but warnings with field inheritance on
signals. Keep decisions about dropping a field, slot, set, extension
or mod in the current builders and validators. Preserve exactly the
existing error order, severity, wording and source locations.

Distinguish raw input bounds from constraints after resolution.
An anchor's Chance and Count still parse like those of any slot.
Apply its stricter rules in `SlotRules` after profile resolution.
Keep the effective minima of one in the editor documentation.
Preserve the vector reader's cast before its infinity check and
its one diagnostic per vector. Ordinary scalars compare before casting.
Keep cross-field and graph logic in code, including Ref versus Prefab,
paired vectors, conditional y, Extend restrictions, duplicate IDs,
cycle handling, owner lookup, prefab checks and pinned targets.
Reference these rules from descriptions and tests. The editor uses
the shared declarations plus XSD-specific syntax for representable
constraints. Keep XSD approximations explicit. Preserve the existing
loader's supported language even where XSD 1.0 is less expressive.

### Compatibility checks for the amendment

1. Retain the proven pre-change binaries and manifests outside the
   checkout before rebuilding. Differentially load the same clean
   fixtures and a deterministic corpus of valid and damaged XML
   through both versions in separate processes. Include omissions,
   typos, empty and blank values, boundaries, invalid choices,
   inherited values, extensions, signals and anchors. Include malformed
   Mode, duplicate Signal, misspelled placement and vector versus scalar
   inputs just above float.MaxValue and far beyond it. Compare ordered
   diagnostics and the surviving registry and resolved values on every
   input, including damaged documents. Use the complete fixture's dump
   with supplied game data. Record counts and investigate every difference.
2. Extend the normal tests for shared rule identity or behaviour.
   Exercise boundary acceptance and rejection through the reader,
   mixed warning and error policies, source fallback and semantic
   restrictions after inheritance. Prove a wrong rule, changed bound
   or missing required declaration is caught. Keep independent
   assertions for the intended grammar and scalar semantics, including
   explicit false, zero, signs, Unicode trimming and case.
3. Exercise the real load path in the existing Torch case. Regenerate
   and check both XSDs, revalidate examples and run the complete
   two-start suite again. Record results separately from the original
   reference-only run. Update the design, notes, guide and handoff
   to explain what the live mod now consumes. Obtain a fresh Astra
   review of the revised result before requesting the two result
   commits. No push or Workshop upload.

## 5. Verification and delivery

1. Extend `KnownNamesTests`. Walk both `XmlRoot` declarations, inherited
   fields, child and list types, attributes and text by reflection.
   Record every incoming edge before breaking cycles. Compare in both
   directions with the full names table and the effective catalogue,
   including orphan keys, duplicate declarations, missing descriptions,
   stale overrides, text and repetition. A unit-only checker takes
   supplied rows. Prove it detects a deletion, an extra row, a duplicate
   and a wrong parent or multiplicity. Reflection verifies the XML
   string fields. Check semantic types independently with reader-backed
   examples. For example, `Chance="0.6"` must load as a probability,
   and changing the metadata to boolean must fail that check.
   No production self-test.
2. Extend `CompleteContentTests` and add schema tests. Require examples
   covering every supported context and field. Pin forbidden and
   warning-only cases with exact consequences. Check representative
   semantic differences, defaults and explicit overrides against the
   registry and origins, including profiles and extensions. Run the
   unchanged snapshot and the existing content and parser tests.
3. Compile the generated bytes using `XmlSchemaSet` with resolution
   disabled. Validate both roots, all positive example sets, the
   shipped example and add-on content, nested entries, reordered fields
   and repeated children. Require both the loader and XSD to accept
   whitespace around `Atmosphere` (including a nonbreaking space)
   and an anchor line with `FaceParent="false"`.
   Reject wrong roots, unknown names, misplaced
   children, missing unconditional attributes, bad version, invalid
   enums and forbidden anchor placements. Include a document accepted
   by the XSD but rejected by the loader. Verify annotated declarations
   and stable bytes across cultures, both checked-in outputs and CLI
   check mode. Document regeneration and actual validation limits.
4. Exercise a small representative lookup in the existing
   `example-content-loads` Torch case so the game compiles and executes
   the catalogue. Keep both case lists and both starts. Run
   `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590` on
   `SY-Torch-DevServer` only. Keep the tree unchanged during the run.
   Save build and unit results, game version, run ID, report, matching
   Keen excerpts and file hashes in `SY-Phase11-Work\Task5a`.
5. Update design §4.2, implementation notes, roadmap, phase plan and
   handoff. Record the generated paths, counts, checks and limitations.
   No Workshop upload. Obtain an independent Astra plan review and
   Hendrik's approval before committing the plan. After implementation
   and testing obtain a fresh Astra result review and Hendrik's approval
   for two commits, first code, generated files and tests, then docs.
   Stay on local `master`. No push.
