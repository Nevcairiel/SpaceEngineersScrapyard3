# Phase 11 Task 5b — Valid content regression coverage

**Plan reviewed by Astra, 2026-12-15.** Start at `4483c47` on `master`.
Follow the [approved scope](2026-12-14-phase-11-authoring-and-settings.md#task-5b--valid-content-regression-coverage)
and [working agreement](2026-12-15-phase-11-handoff.md#working-agreement).
Task 5a finished with 3,347 unit tests and 41 Torch cases passing.

## What must fail

The loader reads `Workshop/Station.MaxHeightVariation` correctly today.
Ignoring the inline entry's `3` silently selects the `Low` profile's `2`.
All six existing tests in [CompleteContentTests.cs](../../projects/ScrapyardUnitTests/Content/CompleteContentTests.cs)
passed with that change. A second entry, `Workshop/Hut`, explicitly sets
`2` over the same profile. Losing that override changes only the source.
The tests must catch both mistakes independently before Task 6 uses
resolved values and their sources in diagnostics.

Limit implementation to the unit tests and three expected text files
under [Content](../../projects/ScrapyardUnitTests/Content). Keep the loader,
mod scripts, XML fixtures, generated schemas and game cases unchanged.
These checks cover the resolved output of the two fixture sets. They
cannot distinguish inputs that leave both the output and its recorded
origins unchanged.

## 1. Compare both registries

- Keep the `Complete`, then `CompleteAddOn` load order, custom prefabs and
  [Complete/Expected.txt](../../projects/ScrapyardUnitTests/Content/Complete/Expected.txt)
  byte for byte. Preserve the existing XML name and definition field
  coverage tests, exceptions, schema hints and focused assertions.
- Extract the current schema example load into a helper. Register
  `SchemaExamples` once with `FolderContentFiles`. Let `ContentLoader.Load`
  read the [manifest](../../projects/ScrapyardUnitTests/Content/SchemaExamples/Scrapyard/Manifest.xml)
  and follow its [More.xml](../../projects/ScrapyardUnitTests/Content/SchemaExamples/Scrapyard/More.xml)
  reference. Supply just those two documents to `FakeGameData.For`.
  Keep `Restricted.xml` out of both the load and fake game data.
  Require an empty message list and zero disabled items for each set.
- Use a fresh `Dump` per registry. Reuse its full output and formatting
  for `SchemaExamples/Expected.txt`. Extract the comparison so each
  expectation has its own actual file in the test output directory.
  Normalize CRLF on read, keep LF in Git and report the first differing
  line, expected and actual text, and path to the complete actual file.
  Missing expectations fail. Tests never overwrite them.
- Check the new dump against the XML, profile and default rules, qualified
  references, generated pools and fake prefab measurements before accepting
  it. Pin Station's `3f` and direct origin explicitly in the existing focused
  example test. Run the snapshot comparison as a separate test so that a
  focused failure cannot hide a missing snapshot check.

## 2. Compare origins separately

The field dump skips the `Origins` properties. Add a small test-only
writer and compare its output with `Complete/Origins.txt` and
`SchemaExamples/Origins.txt` in independent tests. Use the public
[ValueOrigins](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Content/ValueOrigins.cs)
declaration and indexer. Keep the existing field dump unchanged.

Visit all structures (including inline entries) and themes by ordinal
registry key. Visit each theme anchor and all structure and theme slots
in resolved list order, including extensions. Identify each row by
definition type, qualified key, anchor or indexed slot where applicable,
and field. Include `Declaration` once per object in addition to these keys.

| Object | Resolved keys |
| --- | --- |
| Structure | `GroundOffset`, `MaxSlope`, `MaxHeightVariation`, `Processing`, `Loot`, `DefaultLoot` |
| Theme | `Owner`, `Conditions`, `Signal.Enabled`, `Signal.Label`, `Signal.Colour`, `Loot` |
| Anchor or slot | `Required`, `Count`, `Chance`, `Spacing`, `Placement` |

Record `OriginKind` and the complete nullable location (`Mod`, `File`,
`Kind`, `Id`). Distinguish built-in null locations, null IDs on defaults
and empty strings. A missing origin or key must fail with its object
path. Check the key lists against [ValueOriginTests.cs](../../projects/ScrapyardUnitTests/Content/ValueOriginTests.cs)
and the calls to `Pick` in [ValueResolver.cs](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Content/ValueResolver.cs).
No private dictionary access or production changes.

Review every expected source against the declarations and inheritance
rules. The XML gives these cross-checks for the initial review.

| Fixture | Structures | Themes | Anchors | Other slots | Origin rows including declarations |
| --- | ---: | ---: | ---: | ---: | ---: |
| Complete with add-on | 8 | 3 | 3 | 8 | 143 |
| SchemaExamples | 5 | 2 | 2 | 4 | 85 |

In particular, Station and Bay both resolve to `Workshop/Clean`.
Station states `Processing` directly in the manifest. Bay inherits it
from `Low` in `More.xml`. Check Hut's direct height, Depot's profile
placement and Yard's independent signal sources. In Complete check
Fence's explicit empty overrides, Tank and Tower's pool profile,
Hangar's default loot and both extensions to Farm. Account for all six
origin kinds across the two sets.

## 3. Prove the tests discriminate

Run the focused tests on the intended sources first. Use two independent
scratch copies under `..\SY-Phase11-Work\Task5b` with the same proposed
tests and expectations. Copy tracked sources and the new files, excluding
build outputs and junctions. Verify that the test project compiles the
scratch core and reads the scratch fixtures. Rebuild each copy with
`dotnet test projects/ScrapyardUnitTests/ScrapyardUnitTests.csproj --filter FullyQualifiedName~CompleteContentTests`.

In each copy change only [DefinitionBuilder.AddStructure](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Content/DefinitionBuilder.cs)
immediately after the `StructureValues` read. Clear the parsed nullable
`MaxHeightVariation` for exactly one inline entry in `Workshop`. Leave
the XML, profile, expected files and test code intact.

1. **Station.** Require the schema registry comparison to report `3`
   becoming `2`, the focused assertion to fail and the source comparison
   to show Direct becoming Profile at `Low`.
2. **Hut.** Require both field snapshots and focused value tests to pass.
   Only the schema origin comparison should fail, with exactly one row
   changing from Hut in the manifest to `Low` in `More.xml`. The value
   stays `2`.

Both loads must remain clean and all Complete checks must pass. Save
each scratch diff, test output and actual versus expected differences.
A build failure or unrelated red test does not demonstrate coverage.

## 4. Verification and delivery

Obtain Hendrik's approval and commit the reviewed plan before
implementation. Then verify the original expectation and
XML inputs against the starting commit and run the [full suite](2026-12-15-phase-11-handoff.md#evidence-and-player-testing)
on the unchanged intended tree. Specify the dev server explicitly so
`SCRAPYARD_TORCH` cannot redirect the run.

```powershell
powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590 -ServerPath D:\Modding\SpaceEngineers\SY-Torch-DevServer
```

Retain the build and unit results, both
Torch starts (35 + 6), matching Keen excerpts, result file with run ID
and core hashes alongside the scratch evidence. No Workshop or player run.

Record the checks and limits in the implementation notes and update the
phase plan, roadmap and handoff for Task 6. Have a fresh Astra reviewer
check the expectations, changes and evidence without running the game.
Obtain Hendrik's approval for the tests and expectations commit and the
following documentation commit. Stay on local `master`. No push.
