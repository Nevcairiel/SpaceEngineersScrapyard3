# Phase 11 Task 2 — Settings, validation and value sources

Approved by Hendrik after two reviews by Fable 5.2 on 2026-12-14.
Builds on `6cb0225` and the approved
[settings contract](2026-12-14-phase-11-authoring-and-settings.md#settings-contract).
Paths below are relative to the [core scripts](../../mods/ScrapyardCore/Data/Scripts/Scrapyard).

## Boundary

Implement the pure data model, parsing, template, validation, resolution
and provenance. Hendrik decided during review that all global settings
are admin-only. Content mods control only content-specific values.
Do not apply new values to live consumers, change a save or write a
file in Task 2. Task 3 wires storage,
validation and consumers. Task 4 edits the original text. Task 5 handles
signal changes and Task 6 presents diagnostics. No player session or
Workshop update is needed here.

Until Task 3, diagnostics describe validation and the resolved candidate
only. They must never claim that a setting took effect. The resolver
emits the candidate's area and heading warnings once using
`DirectorSettings.Warnings()` with the actual values and rounded gap.
The existing session call still checks its own built-ins, which give no
warnings. Remove that second call when Task 3 uses the resolved instance.

## Catalogue and consumers

Introduce `Engine/Settings` with a single ordered catalogue of 32 keys.
Each entry carries a group, XML name, purpose, units, range or choices,
application time and typed C# 6 accessors. Use the
existing typed settings and constants for fresh per-load values. Avoid
reflection, mutable shared settings and a second defaults table in code.
Keep explicit inputs distinct from effective values and from their
sources. Expose read and format by key for later commands. Chat lookup
can ignore case. XML group and field names are case-sensitive.

Keep the type, default, constraints, related keys and application time
available as data. Generate XML comments and examples from these facts
and the field description. Later command help and the Phase 13 wiki
generator should be able to use them without parsing formatted text.
The generator and changes to command help are outside Task 2.

`WorldSettings` owns fresh `DirectorSettings`, `SignalSettings` and
`LootSettings` objects plus typed `DirectorEnabled`, `Debug`, spawn,
burial and tracking fields. Initialise these from `SpawnSettings`,
`TrackingSettings` and `ContentValidator.StaticBurial`, with true for
the director switch and false for debug. A resolution holds this
aggregate, explicit inputs, diagnostics and the origin of each key
(built-in or admin world file). Keep it independent of the content
registry. Never reuse a previous load's values.

| Keys in each group and current defaults | Validation and relevant consumers |
| --- | --- |
| Director.Enabled true | Startup and live switch in Director and ScrapyardSession. |
| Director.RunIntervalTicks 60, PlayersPerRun 4 | Positive integers. Director run and due-player budget. |
| Director.EvaluationIntervalTicks 900, RetryDelayTicks 3600, SpawnCooldownTicks 7200 | Nonnegative. Zero allows evaluation each run, no retry delay or no cooldown respectively. |
| Director.TravelDistanceTrigger 6000, TravelSeen 50, HeadingLifeTicks 7200 | Trigger positive, other values nonnegative. Travel and Director. Zero life retains a heading only within one evaluation. |
| Director.SpawnChancePerTrigger 0.6 | Inclusive 0 to 1. Director roll. |
| Director.AreaRadius 15000, MaxClustersPerArea 10 | Nonnegative. Director area check. A zero limit refuses all attempts. |
| Director.MaxSpawnsInFlight 1 | Accept 1 only while reservations allow overlapping clearance margins. See design §5. Do not enable unsafe concurrent jobs through XML. |
| Director.MinSpawnDistance 2500, MaxSpawnDistance 10000 | Nonnegative minimum, positive maximum, minimum at most maximum. PlacementJob and CandidateRing still check each cluster's radius separately. |
| Director.MinPlayerDistance 2500, MinGridClearance 300 | Nonnegative. PlayersCheck, ClustersCheck and GridsCheck capture these at construction. |
| Director.MaxCandidatesPerJob 24, CandidatesPerTick 4 | Positive integers. PlacementJob limits and DirectorStatus. |
| Spawn.BlocksPerTick 1000, SamplesPerTick 500, PieceTimeoutTicks 600 | Positive integers. ScrapyardSession and SpawnRunner share the sample budget. SpawnJob increments its int counter before comparing, so require timeout below int.MaxValue. |
| Spawn.StaticBurial 0.5 | Positive finite float in metres, checked after conversion to float. Require a positive minimum deliberately so static pieces enter terrain. Warn above 2.5 m (one large block). ContentValidator.Measure and PieceStand must agree. |
| Tracking.EndedClusterMemoryTicks 36000, OwnSplitFrames 2 | Nonnegative long and int respectively. Limit OwnSplitFrames to 60 inclusive, one simulation second, to bound delayed loot and attribution of later splits. ClusterTable forgets ended rows. ClusterTracker and LootQueue share the split window. |
| Loot.ContainersPerTick 25 | Nonnegative integer. Zero disables queued container processing in LootQueue. |
| Signals.Enabled false, VisibleRange 8000, DiscoveryRange 2000, IntervalSeconds 15, VisibleSeconds 3 | Positive visible range, nonnegative discovery range, positive int seconds with visible at most interval. Check SignalDisplay.Valid including doubled range squared. SignalScan, SignalServer, SignalView and SignalLink. |
| Logging.Debug false | Detailed logging in Task 6. |

Use the [application table](2026-12-14-phase-11-authoring-and-settings.md#when-changes-take-effect).
All 32 keys are admin-only. No string-valued fields in version 1.

Use the same invariant parser for each world scalar and later chat value. Its number syntax is deliberately independent of
`ValueParser.Number`. Trim surrounding XML whitespace. Accept only:

- `true` or `false` in lowercase.
- Integers with one or more ASCII digits. Use signed 32-bit storage
  unless stated otherwise. Allow leading zeros. Reject either sign,
  including `+1` and `-0`.
- Floating point with one or more ASCII digits, optional decimal point
  followed by at least one digit, then optional `e` or `E`, an optional
  exponent sign and at least one exponent digit. Leading zeros are
  valid. Reject signs on the mantissa, separators, overflow, non-finite
  results and nonzero inputs that underflow to zero in the target type.
  Format invariantly. Prefer the compact `R` representation only if
  parsing it back yields the identical value. Fall back to `G17` for
  double and `G9` for float. Test exact round trips on net48 x64.

Set `MaxDistanceMetres` to 1,000,000,000 inclusive for all Director
distances (trigger, seen, radius, both spawn bounds, player and grid
clearance), both Signals ranges and Spawn.StaticBurial. This bound leaves
room for planet-scale sites and for doubling, adding a normal cluster
radius and squaring. Keep the scan's independent geometry checks for
invalid saved radii. Use long ticks for seconds. Warn if discovery
range exceeds visible range or the area limit is zero. Keep the
100000 sample limit internal.

## Inputs and resolution

1. **World XML.** Generate the documented version 1 template from the
   catalogue, with all examples commented and a header covering manual
   edits, built-in defaults, backups and permanent discovery. Render LF.
   Expose canonical active and commented example renderers for Task 4.
   Accept only the unqualified `ScrapyardSettings` root and a single
   `Version` attribute with literal value `1`. Null means absent, eligible
   for first-use generation. Empty or whitespace-only means an unreadable
   file, possibly from an interrupted write. Never regenerate over it.

   For a present file check the DTD guard first, followed by empty or
   whitespace-only text, root name, serializer, structural scan and
   Version in that order. Stop on the first fatal error. Validate individual
   fields only after these checks pass.

   Reject the literal `<!DOCTYPE` anywhere before invoking any XML
   deserializer, including in an internal subset test. This conservative
   guard also rejects the literal in a comment. Use an injected
   `IContentFiles.FromXml`-style operation on a root-only DTO solely
   for well-formedness. Read every value and attribute from a pure
   structural scan of the original text. Do not mix serializer text
   and scanner values. Respect quoted attributes, comments, CDATA and
   processing instruction boundaries. No DOM or mod reflection.

   Empty or whitespace-only files, malformed XML (including undefined
   entities), DTDs, invalid roots, unexpected root attributes, invalid
   versions and incomplete scans invalidate the entire file. Reject
   trailing text or a second root even if the serializer stops early.
   Allow XML whitespace, comments and processing instructions after
   the root. Return an explicit
   unsafe-to-write state with no overrides and built-in values
   for every field. Ignore comments between elements. Unknown groups, keys,
   attributes on groups or scalars, stray non-whitespace text and
   namespace declarations are errors. Reject an affected group or
   scalar, retaining independent valid siblings. Stray text directly
   in the root gets an error without losing valid groups. Reject nested markup,
   comments, CDATA, processing instructions and entity references inside
   a scalar. A legal reference such as `&amp;` or `&#49;` rejects just
   that scalar. Ignore every copy of a repeated group or key. Preserve
   diagnostics and block ambiguous edits in Task 4.
2. **Content XML.** Remove the unused `SettingsXml` placeholder,
   manifest field and `NotYet` mechanism from `ManifestXml`, `KnownNames`
   and `UnknownNameScan`. A direct `<Settings>` in a manifest is
   unsupported. Report one error per block identifying the mod and
   manifest and directing the admin to `ScrapyardSettings.xml`. Skip
   its entire subtree without losing valid sibling definitions. Handle
   this before the namespace branch, even for `<Settings xmlns="…">`.
   Leave `UnknownNameScan.InRoot` unmarked. Elsewhere use the normal
   unknown-element rules for the containing definition. Do not
   introduce a `Setting` schema, storage for suggestions or manifest
   precedence. Preserve `Defaults`, profiles and per-theme signals.
   Keep the existing content load signature and manifest version.
3. **Sources.** Start with built-ins and overlay only valid admin
   values. An explicit value equal to its default still has world
   origin. Reset removes the world entry before resolving again and
   returns the key to its built-in default. Recheck coupled fields.
   A reset that would invalidate the other explicit member must fail
   without mutation in the later chat path. Do not populate the file
   with active defaults. Content load order never affects world keys.
4. **Coupled values.** Treat spawn bounds and signal durations as two
   independent pairs. Validate each supplied pair together, filling
   omitted members from built-ins. If either member is invalid or the
   combination fails on load, restore both built-in values and origins.
   For example, a minimum of 12000 alone fails against the built-in
   maximum of 10000. Explain which inputs failed, the partner, the remedy
   and both selected values. Other fields survive. Use errors for invalid
   scalars, schema problems, duplicates, unknown and content-only keys.
   Use warnings for pair fallback and tuning advice. Invalid scalars in
   pairs still get their own error. Emit deterministic diagnostics with
   file, field, offending value and source, using logical paths.
5. **Content origins.** Store per-field origins on the resolved structure,
   theme and slot objects as properties. Record them in `ValueResolver`
   at selection time. Distinguish built-in, direct, profile (including
   pool-selected profiles), mod defaults and extension declarations.
   Cover structure GroundOffset, MaxSlope, MaxHeightVariation, Processing
   and Loot, theme Owner, Conditions, Loot and each Signal field, and
   slot Count, Chance, Spacing (including Defaults.Spacing), Required
   and Placement as a whole. Leave ProcessingFrom and LootFrom unchanged.
   Use the existing definition, slot and `Where` identities. Carry the
   contributing mod and file for extensions through `RegistryMerger`.
   Preserve the distinction between absent loot, explicit empty loot,
   theme fallback and the anchor mod's defaults. Direct fields use their
   declaring definition. Preserve existing reference qualification,
   validation, extension order and replacement behaviour. No new content
   merge modes. Never infer origin by comparing final values.

## Verification

- Add unit tests under `projects/ScrapyardUnitTests` for catalogue coverage
  and typed defaults, invariant round trips under a different culture,
  numeric bounds, zero meanings, finite checks, warnings and timing.
  Verify independent typed assignment and isolation
  across loads. Use test-only reflection to map every public field of
  DirectorSettings, SignalSettings and LootSettings and every public
  constant of SpawnSettings and TrackingSettings to exactly one key.
  Require source coverage for StructureValues, SlotValues,
  SignalValues and ModDefaults, including their nested groups.
- Parse the fresh template, activate every example individually and
  round-trip all active values. Check the phase excerpt has exactly two
  overrides. Exercise malformed files, future versions, XML comments,
  duplicates, namespaces, nested values, attributes, unknown keys and
  diagnostics for invalid pairs with one or both members explicit.
  Include a deserializer spy proving a DTD never reaches it, empty files, split text, strict
  Version and theme or structure entries with a content-only remedy.
  Distinguish trailing data and undefined entities from valid trailing
  comments and legal entity references inside a scalar. Check that a
  serializer which stops at the first closing root cannot hide extra data.
  No description contains `--`. Check LF and exact write/reset example
  rendering. Test lower and upper bounds, overflows and float underflow.
- Cover explicit reset, values equal to defaults, invalid manifest
  settings, reordered mods, rejected mods and duplicate ids. Exercise
  the real loader with empty, repeated, namespaced, misplaced and
  populated `Settings` blocks, including a manifest without Defaults.
  Update `UnknownNameEffectTests` and `CompleteContentTests`. Remove
  the unsupported element from the complete manifest and its former
  warning from `Expected.txt`. Update the summary to zero warnings
  and verify every other line. Preserve the
  reflection-based schema and definition coverage tests. Check origins
  with equal inherited values, cross-mod profiles and extended slots.
- Run the solution build, unit tests and both offline Torch sessions via
  `tools/Run-Tests.ps1 -TimeoutSeconds 590`. Retain the run id, report,
  output and Keen excerpts against the 2916 unit / 38 game baseline.
  Task 3 owns in-game settings-file checks. Obtain a fresh independent
  result review and Hendrik's approval before code and documentation
  commits. No push.
