# A pool in a pool weighs what is in it: Implementation Plan

**24 December 2026 · Requested and approved by Hendrik, with the new
default. Done the same day,** see the
[result](../Scrapyard-Implementation-Notes.md#the-weight-of-a-pool-in-a-pool-24-december-2026).
It came before part 2 of the
[conversion](https://github.com/Nevcairiel/SpaceEngineersScrapyard3Conversion/blob/master/docs/2026-12-23-conversion-design.md).
Opus implements it task by task (superpowers:executing-plans); reviews
follow [CLAUDE.md](../../CLAUDE.md#reviews).

**Goal:** A pool entry that names another pool and has no `Weight` weighs
as much as the entries of that pool together.

**Architecture:** The definition keeps whether a `Weight` was written.
`PoolPick` works out the weight of an entry when it draws, because it
depends on the planet and on whether a piece must be given. The converted
content then drops its three hardcoded sums.

**Tech stack:** C# 6 mod scripts, xUnit, Python 3.11.

**Spec:** the section below, and the [Design](../Scrapyard-Reimplementation-Design.md),
*Pool* (lines 495–511).

## Design

Today such an entry weighs 1. A pool whose pieces should be as common as
those beside it needs their sum as its `Weight`, worked out by hand and
again whenever the inner pool changes. `Vehicles.xml` has three, each
built on the one before: 16.5, 37 and 46.

| The entry | Its weight |
|---|---|
| Names or writes a structure, no `Weight` | 1, as today |
| Names a pool, no `Weight` | The sum over the pool's entries, at every level, plus its `NothingWeight` |
| Has a `Weight` | That number, for the pool as a whole, as today. 0 disables it |

- **Conditions.** Only entries that can be drawn on the planet count. A
  pool with nothing to give there is passed over, as today.
- **`NothingWeight` of the inner pool** counts, so its gaps don't make its
  pieces more common. Where a piece must be given (an anchor, the first
  piece of a line) no `NothingWeight` counts, as today.
- **Extensions.** What another mod adds to the inner pool raises its weight.
- So a piece comes as often as if all entries stood in one list.

**Approaches.** Hendrik chose the new default. An opt-in such as
`Weight="Sum"` would break nothing but leave the fragile case the default.
A `Weight` that multiplies the sum would need fractions worked out by hand
for a pool of equally common sets, such as `Trains`.

**The price.** Sets that should be equally common need `Weight="1"` now.
That is `Trains` in the conversion and `Clutter` in the example add-on.

## Global constraints

- A breaking change of a content definition: `feat(spawning)!` with a
  `BREAKING CHANGE:` footer. `SchemaVersion` stays 1, as the mod is not
  public and all content is ours.
- The odds of every pool in the example mods and the conversion stay as
  they are. No recorded plan or in-game expected file may change.
- The order of draws stays: one `NextDouble` for each pool passed through,
  entries in list order, "nothing" last, sums as doubles.
- LF line endings. Code and documents in separate commits. Don't change
  `mods`, `tools` or the conversion's `Content` while a server run uses them.

## Review focus

- `Weight="1"` on a pool is not the same as no `Weight`.
- An inner pool with entries for some planets only: its weight differs by planet.
- An inner pool with a `NothingWeight`, drawn from freely and by an anchor.
- An inner pool that can give nothing here but has a `NothingWeight`: it
  weighs 0, also two levels down.
- An extension by another mod raises the weight of the pool it adds to.

Task 1 has a test for each.

---

### Task 1: The engine

**Files:**
- Modify, under `mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine`:
  `Content/Definitions/PoolDef.cs`, `Planning/PoolPick.cs`,
  `Reports/Inspection.cs`, `Content/Schema/ContentSchema.Definitions.cs`
- Modify: `mods/ScrapyardExampleAddOn/Scrapyard/Manifest.xml`
- Regenerate: `mods/ScrapyardCore/Scrapyard/Scrapyard.xsd`, `mods/ScrapyardExample/Scrapyard/Scrapyard.xsd`
- Test, under `projects/ScrapyardUnitTests`: `Planning/PlanContent.cs`,
  `Planning/PoolPickTests.cs`, `Content/RegistryMergerTests.cs`,
  `Content/StructureAndPoolTests.cs`, `Content/ExampleContentTests.cs`,
  `Content/EditorSchemaTests.cs`, `Reports/ReportContentTests.cs`,
  `Content/Complete/Expected.txt`, `Content/SchemaExamples/Expected.txt`
- Documents: `docs/Scrapyard-Reimplementation-Design.md`,
  `docs/Scrapyard-Implementation-Notes.md`, `docs/Content-XML.md`

**Interfaces:**
- `PoolEntry.ExplicitWeight` becomes `public` (the unit tests are another
  assembly). `PoolEntry.Weight` stays 1 when none is written, so the
  checks for `Weight > 0` in `ContentValidator` hold as they are.
- `PoolPick.WeightOf(ContentRegistry registry, PoolEntry entry, PlanetInfo planet, bool mustGive)`,
  `public static double`: what the entry weighs in a draw, 0 when it can't
  be drawn. With `planet` null every condition counts as held.
- `PlanContent.Unweighted(string id, ConditionSet conditions = null)`: an
  entry without a written weight. `PlanContent.Entry` sets
  `ExplicitWeight = true`, so the tests that use it keep their meaning.

- [x] **Step 1: Write the failing tests**

`PoolPickTests`, with a structure `D` added. `U` is `Unweighted`, `A 2` an
`Entry` with that weight, `n` the `NothingWeight`; planets are `EarthLike` unless named:

| Test | Pools | Asserts |
|---|---|---|
| `APoolWithoutAWeightWeighsWhatItsEntriesWeigh` | `Inner`: B 1, C 3. `P`: A 2, U Inner | Weight 4; shares A 30–37, B 13–20, C 47–53 |
| `AWrittenWeightIsThatOfTheWholePool` | The same with Inner 1, and with Inner 0 | Weight 1, and 0 |
| `TheSumGoesThroughEveryLevel` | `Core`, n 2: A 1, B 2. `Mid`: C 1, U Core. `P`: D 2, U Mid | Weight of Mid 6, with `mustGive` 4; with Core 7 written in `Mid`, 8 both ways |
| `OnlyWhatCanBeDrawnOnThePlanetCounts` | `Inner`: A 3 on the Moon only, B 1. `P`: C 1, U Inner | Weight 1, on the Moon 4, with planet null 4 |
| `TheInnerNothingCountsUnlessAPieceMustCome` | `Inner`, n 2: B 1, C 1. `P`: A 4, U Inner | Weight 4, with `mustGive` 2; shares "" 22–28, A 47–53; with `mustGive` A 63–70 |
| `APoolWithNothingToGiveWeighsNothing` | `Inner`, n 5: A 1 on the Moon only. `Mid`, n 5: U Inner. `P`: B 1, U Mid | Weight of Inner and Mid 0; share of B 100 |
| `ASummedWeightKeepsThePlacesInTheList` (theory) | `Inner`: B 1, C 1. `P`, n 1: A 1, U Inner | `FixedRandom` .2499 A, .25 B, .74 C, .75 null |
| `ASummedWeightTakesNoDrawOfItsOwn` | As the row above | A pick that passes both pools makes 2 draws |

`RegistryMergerTests.AnExtensionRaisesTheWeightOfThePool`: mod A has `Inner`
with one prefab and `Outer` with `<Entry Ref="Inner" />`; mod B extends
`A/Inner` with a prefab of `Weight="3"`. `WeightOf` of the entry in `Outer`,
planet null, is 4.

`StructureAndPoolTests.PoolWithReferences` also asserts `ExplicitWeight` true, false.

`ExampleContentTests.TheAddOnAddsToTheExampleAndBuildsOnIt` also asserts
that `WeightOf`, planet null, gives 1, 1 and 3 for the entries of the add-on's
`Clutter`, and 1 for `Dumpsters` in the example's. Not the field `Weight`,
which would be 1 without the edit to the add-on too.

`ReportContentTests.APoolWithoutAWeightShowsItsSum`: `Inner` with
`NothingWeight="1"`, a prefab of `Weight="0.1"` and one that is allowed on the
Moon only; `Outer` with `<Entry Ref="Inner" />` shows
`A/Inner  Weight 2.1 [sum of the pool]`, and with `Weight="1"`
`A/Inner  Weight 1 [direct]`.

`EditorSchemaTests`, beside the other help texts: that of `Pool_Entry`,
`Weight` contains "For a pool, the sum of its entries' weights and its NothingWeight."

- [x] **Step 2: Run them and see them fail**

First make `ExplicitWeight` public, add `Unweighted`, and add `WeightOf`
returning `entry.Weight`, so that it compiles.

Run: `dotnet test Scrapyard.sln --filter "FullyQualifiedName~PoolPick|FullyQualifiedName~RegistryMerger|FullyQualifiedName~StructureAndPool|FullyQualifiedName~ExampleContent|FullyQualifiedName~ReportContent|FullyQualifiedName~EditorSchema"`
Expected: the new tests fail. Those that hold already and only guard the
result are `AWrittenWeightIsThatOfTheWholePool`, `PoolWithReferences`,
`ASummedWeightTakesNoDrawOfItsOwn` and the assertion on the example add-on.

- [x] **Step 3: Implement it**

- `WeightOf` takes the place of `MayBeDrawn`: 0 if the weight is 0, a
  condition fails or the target can't give; the written weight, or 1 for a
  structure; else the sum of `WeightOf` over the pool's entries plus, unless
  `mustGive`, its `NothingWeight`. A sum of 0 over the entries gives 0, without
  the `NothingWeight`.
- `From` keeps the weights it has worked out beside its list of entries
  and uses them for both the total and the draw. `CanGive` still stops at the
  first entry that can give.
- The comment on `PoolPick` says that a weight may be a sum, and why it is
  worked out at the draw. Nothing is cached: pools are few levels deep, and
  cycles are gone by then.
- `Inspection.Pool` gets the registry. For an entry without a `Weight` that
  names a pool it prints `(float)WeightOf(registry, entry, null, false)`
  and `[sum of the pool]`. All others print as now.
- The schema's omission text for `Weight` on `Entry`: "1 for a structure.
  For a pool, the sum of its entries' weights and its NothingWeight. The
  NothingWeight is left out where a piece must be given."
- In the add-on's `Clutter`, `<Entry Ref="Troughs" Weight="1" />`, with a
  comment: a pool without a `Weight` weighs what its entries weigh together,
  here 3; with 1 it comes as often as the dumpster.

- [x] **Step 4: Regenerate and look at every difference**

Run: `dotnet run --project projects/ContentSchema -- --write`, then the
tests, and copy the `*.Actual.txt` of the two expected files over them.
Expected: both only gain `ExplicitWeight` lines under each `PoolEntry`. The
schemas differ in the text on `Weight` of an entry only. `Planning/Recorded`
and `Reports/Expected` don't change.

- [x] **Step 5: Run everything**

Run: `dotnet test Scrapyard.sln` and
`dotnet run --project projects/ContentSchema -- --check`
Expected: all pass, both schemas verified.

- [x] **Step 6: Commit the code, then the documents**

`feat(spawning)!: weigh a pool in a pool by its entries`, with the footer
`BREAKING CHANGE: A pool entry that names a pool and has no Weight weighs
what the entries of that pool weigh together, no longer 1.`

The Design's *Pool* (495–511) says the rule with one example. The notes on
the order of draws (751) say what is summed. `Content-XML.md` gets the rule
beside the other points on entries, with `Weight="1"` for sets that are to be
equally common. It names the case most likely to surprise: an extension
that adds a large pool to another mod's pool brings all of its weight along.
The part on `/sy show pool` says that the sum shown counts every entry, while
conditions and an anchor can lower it. Commit as `docs(content)`.

### Task 2: The conversion

In `D:\Modding\SpaceEngineers\SY-Content`. A test holds the files against
what the script writes, so the script changes with them.

**Files:**
- Modify: `tools/convert.py` (`structure_files`, `_entries`, `_pool`,
  `_manifest`), `tools/tests/test_convert.py`,
  `docs/2026-12-23-conversion-design.md` (line 110)
- Regenerate: `Content/`, with `Scrapyard.xsd` from the example mod

**The weights:**

| Pool | Entry | Today | After |
|---|---|---|---|
| `ParkedVehicles` | `DeckVehicles` | 16.5 | None, which gives 16.5 |
| | Its own two | 1 | 1 |
| `RoadVehicles` | `ParkedVehicles` | 37 | None, which gives 18.5 |
| | Antonio Vanderas #03 | 2 | 1, not written |
| | The seven Flatliners | 1 | 0.5 |
| `CivilianVehicles` | `RoadVehicles` | 46 | None, which gives 23 |
| | Its own eleven | 1 | 0.5 |
| `Trains` | The seven sets of track | 1, not written | 1, written |
| | `RailBenches` | 4 | 4 |

- [x] **Step 1: Write the failing test**

- `shares` in `test_convert.py` follows the new rule: an entry without a
  `Weight` that names a pool weighs that pool's entries plus its `NothingWeight`.
- `test_weights_are_on_the_scale_of_the_pool` becomes
  `test_a_pool_in_a_pool_weighs_what_is_in_it` and asserts the table above:
  what is written, and the three sums.
- `test_odds` stays as it is. It holds the pools against the old mod's
  lists: it passes today with the old `shares`, and has to pass again after
  step 3 with the new one.

Run: `python -m unittest discover -s tools/tests -t tools`, with
`SCRAPYARD_REPO` and `SCRAPYARD_GAME_DATA` set as the README says.
Expected: three tests fail. The changed one; the one on what the script
writes, as the example mod's schema changed in task 1; and `test_odds`, for
`Trains` only, whose sets have no `Weight` yet. All others pass.

- [x] **Step 2: Change the script**

- What weighs 1 in a pool with pieces of its own is what weighs 1 in the
  pool it holds, down to the innermost. The entry for a held pool gets no `Weight`.
- A pool that holds only pools writes every `Weight`, also 1.
- The sentences on sums "to be worked out again" go, and with them the
  code in `_pool` that writes them. The comments become:
  - `ParkedVehicles`: "Those the old mod put inside hangars, on highways and
    at service stations. A pool in a pool has no Weight here. It then weighs
    what its entries weigh together, so each piece comes as often as if it
    stood in this list."
  - `RoadVehicles`: "What stands beside a road or a building: those above, and
    some more. The Flatliners are rarer."
  - `CivilianVehicles`: "All civilian vehicles, in the same way: those above,
    and bikes, buses and other odd ones, which are rarer."
  - `Trains`, at its end: "Each has a Weight, or it would weigh what its
    pieces weigh together."
  - The manifest, after "the most common value in a pool is 1": "A pool
    in a pool shares its scale with the one that holds it."

- [x] **Step 3: Write the content and look at every difference**

Run the script as the README says. `git diff Content` shows only the
weights of the table, the comments and the schema. The tests pass.

- [x] **Step 4: Commit the script with the content, then the document**

`feat(content): let a pool in a pool weigh what is in it`; `docs(content)`.

### Task 3: In the game

- [x] The engine's own numbers: a throwaway program in the scratchpad loads
  the conversion with the engine and prints `WeightOf`, planet null, for the
  three entries. Expected: 16.5, 18.5 and 23.
- [x] The full suite: `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590`.
  Expected: `RESULT: passed`, with no expected file changed.
- [x] The full content check of the conversion with `tools/Check-Content.ps1`
  and the committed `accepted.txt`. Expected: `RESULT: passed`, no new warning.
- [x] Note the result and the run ids in the implementation notes and the
  handoff, whose *Start here* then goes on to the plan of part 2.

Then one Opus review over the three tasks and the closing Fable review of
the plan. Hendrik needs no flight: no piece stands differently and no odds change.
