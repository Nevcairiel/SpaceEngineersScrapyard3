# A structure's Yaw turns from the facing it has: Implementation Plan

**24 December 2026 · Requested by Hendrik after part 1 of the
[conversion](https://github.com/Nevcairiel/SpaceEngineersScrapyard3Conversion/blob/master/docs/plans/2026-12-23-part-1-pieces.md).**
To be done before part 2. Opus implements it in this session, task by
task (superpowers:executing-plans); reviews follow [CLAUDE.md](../../CLAUDE.md#reviews).

**Goal:** `Yaw` on a structure turns the piece clockwise from the facing
it would have without it.

**Architecture:** Today `DefinitionBuilder` rewrites `Yaw` as `Up` and
`Forward` on the main grid's axes, which discards the facing of a cockpit
or Remote Control. The definition will keep the angle instead, and
`PieceMeasurer` applies it to the facing it has found. `Up` and `Forward`
stay as they are: absolute, on the main grid's axes. The converted content
is rewritten so that every piece stands exactly as before.

**Tech stack:** C# 6 mod scripts, xUnit, Python 3.11.

**Spec:** [Design](../Scrapyard-Reimplementation-Design.md), the fields of a
structure (`Yaw`, lines 314–321) and the piece frame (lines 375–397).

## What changes for an author

| | Today | After |
|---|---|---|
| `Yaw="0"` | Faces the main grid's forward | The same as no `Yaw` |
| `Yaw="180"` on a vehicle whose Remote Control looks backwards | Depends on how its grid was built | Turns it round |
| The turn is about | The main grid's up | The up of the facing found |
| A prefab with neither cockpit nor Remote Control | Counts from the main grid's forward | The same |
| Several equally good controls that disagree | A `Yaw` silences the warning | The warning stays, as the turn counts from the first. `Up` and `Forward` settle it |
| A copy of a spawned piece that has lost its control and differs otherwise too | Keeps its facing with a `Yaw` | Takes the grid's axes, turned by the `Yaw`, and is reported, as a piece without a `Yaw` is |

A slot's `Yaw` doesn't change: on `Scatter`, `Line` and `Pinned` it already
counts from the parent.

## Global constraints

- `Yaw` together with `Up` or `Forward` stays an error, also at zero degrees.
- The range stays −360 to 360. Quarter turns stay exact, without a −0.
- This is a breaking change of a content definition: `feat(spawning)!`
  with a `BREAKING CHANGE:` footer. `SchemaVersion` stays 1, as the mod is
  not public yet and both mods that use a structure's `Yaw` are ours.
- No piece of the example mod or of the conversion may stand differently.
  In their measures only the line `oriented by:` may change.
- LF line endings. Code and documents in separate commits. Don't change
  `mods`, `tools` or the conversion's `Content` while a server run uses them.

## Review focus

- A copy of a spawned piece whose Remote Control was removed: the saved
  facing already has the turn in it, so it must not be turned twice.
- A copy that still has its Remote Control: it must be turned once.
- A control that lies on its side in its grid: the turn is about the
  control's up, not the grid's.
- A control on a subgrid, or a prefab saved tilted: the same turn.
- A prefab without any control: the turn counts from the main grid.

Task 1 has a test for each.

---

### Task 1: The engine

**Files:**
- Modify, under `mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine`:
  `Content/Definitions/StructureDef.cs`, `Content/DefinitionBuilder.cs`,
  `Content/DefinitionBuilder.Slots.cs`, `Prefabs/OrientationPick.cs`,
  `Prefabs/PieceMeasurer.cs`, `Reports/Inspection.cs`,
  `Content/Schema/ContentSchema.Definitions.cs`,
  `Content/Schema/ContentSchema.Placements.cs`
- Regenerate: `mods/ScrapyardCore/Scrapyard/Scrapyard.xsd`, `mods/ScrapyardExample/Scrapyard/Scrapyard.xsd`
- Test, under `projects/ScrapyardUnitTests`: `Content/StructureAndPoolTests.cs`,
  `Prefabs/PieceMeasurerTests.cs`, `Authoring/CopiedFacingTests.cs`,
  `Content/Complete/Expected.txt`, `Content/SchemaExamples/Expected.txt`, `Reports/Expected/Station.txt`
- Modify: `mods/ScrapyardTests/Expected/PrefabMeasures.txt` (lines 41 and 48)
- Documents: `docs/Scrapyard-Reimplementation-Design.md`, `docs/Content-XML.md`

**Interfaces:**
- `StructureDef.Yaw`, `public float?`, replaces `internal float? AuthoredYaw`.
  With a `Yaw`, `Up` and `Forward` are null.
- `OrientationPick.YawForward(float yaw)`, `public static Vector3` (the
  unit tests are another assembly), moved unchanged from `DefinitionBuilder`. The fixed pin in
  `DefinitionBuilder.Slots.cs` uses it as well.
- `PieceMeasure.Source`, `SourceGrid` and `SourceBlock` name what the turn
  counts from: `Block` or `MainGrid`. `Override` means `Up` and `Forward` only.

- [ ] **Step 1: Write the failing tests**

`StructureAndPoolTests`: `YawIsAQuarterTurnInWholeNumbers` and
`YawOfAnyAngleGivesAForwardOfLengthOne` move to `OrientationPickTests` and
call `OrientationPick.YawForward`. In their place `YawIsKeptAsAnAngle` for
`0`, `90` and `-90`: `Def.Yaw` is the number, `Def.Up` and `Def.Forward` are null.
`AnEntryThatWritesItsStructureTakesAYaw` checks `Def.Yaw == 90` in place of the
`Forward`. `YawWithUpOrForwardIsAnError` checks the whole new message (step 3).

`PieceMeasurerTests`, with `Slab` as in the tests around them:

- `AYawTurnsFromTheControl`: Remote Control looking `Dir.Right`, `Yaw = 90`.
  The grid's `ToPiece` equals that of a slab whose control looks
  `Dir.Backward` and that has no `Yaw`. `Source` is `Block`.
- `AYawOfZeroIsTheSameAsNone`: control looking `Dir.Right`, `Yaw = 0`
  against null; `ToPiece` and `Box` are equal.
- `AYawTurnsAboutTheControlsUp`: control with `Forward = Dir.Down`,
  `Up = Dir.Left`, `Yaw = 90`, on a slab saved with
  `CreateFromYawPitchRoll(.7, -1.1, .4)`. In the grid's axes the piece's up
  stays `Left` and its forward becomes `Cross(Down, Left)`, the control's right.
- `AYawTurnsFromAControlOnASubgrid`: main grid without a control, a second
  grid saved with `CreateRotationY(.5)` with one; `Yaw = 90` gives the
  measure without a `Yaw`, turned a quarter to the right.
- `AYawWithoutAControlTurnsFromTheMainGrid`: `Yaw = 90` equals
  `Up = (0, 1, 0)`, `Forward = (1, 0, 0)`; `Source` is `MainGrid`.
- `AYawDoesNotSettleControlsThatDisagree`: the two controls of
  `SeveralEquallyGoodBlocksAreAWarningThatNamesTheOneUsed` with `Yaw = 0`
  give the same warning.

`CopiedFacingTests`: `Define` takes an optional `yaw`.

- `ACopyIsTurnedOnceByTheYaw`, a theory over a copy without and with its
  control: `Cart` with the control `Facing.Down`, `Facing.Left` and
  `Yaw = 90`, measured `fixed as Trailer`. `Check.Different` is false,
  `ToPiece` equals that of the definition, and its forward is a quarter turn
  from that of the same definition without a `Yaw`. (With the default control
  of `Cart`, `Yaw = 90` would land on the grid's own forward and hide a copy
  that ignores the saved facing.)
- `AChangedCopyIsTurnedFromItsGrid`: the copy has one more block and no
  control. `Check.Different` is true, and its forward is the grid's own
  turned by the `Yaw`.

- [ ] **Step 2: Run them and see them fail**

Run: `dotnet test Scrapyard.sln --filter "FullyQualifiedName~StructureAndPool|FullyQualifiedName~PieceMeasurer|FullyQualifiedName~CopiedFacing|FullyQualifiedName~OrientationPick"`

First add `StructureDef.Yaw` and move `YawForward`, so that it compiles.
Expected: the new tests fail because `PieceMeasurer` ignores `Yaw`, except
`AYawOfZeroIsTheSameAsNone` and `AYawDoesNotSettleControlsThatDisagree`,
which hold already at this point and guard the result.

- [ ] **Step 3: Implement it**

- `DefinitionBuilder` stores the angle and leaves `Up` and `Forward` null.
- In `PieceMeasurer.Rotation` the return of `pick.Rotation` becomes
  `MatrixD.CreateWorld(Vector3D.Zero, (Vector3D)YawForward(yaw), Vector3D.Up) * pick.Rotation`
  when there is a `Yaw`. The branch for a copy that lost its control stays
  as it is: `basis.ToPiece` has the turn in it.
- `Inspection` prints `Yaw` from the new field, as now.
- Schema texts: `Yaw` "Turns the piece clockwise about its up axis, from the
  facing it has without Yaw."; left out "Keep the facing of the prefab, or
  give Up and Forward."; the conditions "Excludes Up and Forward. The prefab's
  cockpit or Remote Control gives the facing, else its main grid."
- The error for both forms no longer calls `Yaw` the short form of the two:
  "has both Yaw and <Up> / <Forward>. Yaw turns the piece from the facing its
  prefab gives, the two state the facing outright; write one or the other".
- Correct the comments on `Yaw`, `Up` and `Forward` in `DefinitionBuilder`
  and `StructureDef`.

- [ ] **Step 4: Regenerate and look at every difference**

Run: `dotnet run --project projects/ContentSchema -- --write`, then the
tests, and copy the `*.Actual.txt` of the three expected files over them.
Expected: only `Yaw`, `Up`, `Forward`, `Source` and `Frame` lines differ, and
the geometry only where a prefab has a control that looks elsewhere. In
`PrefabMeasures.txt` the two `oriented by:` lines become what
`tools/prefab_measure.py` of the conversion says for the fences without a
`Yaw` (`Block on grid 0, RemoteControl/…`). Nothing else in that file changes.

- [ ] **Step 5: Run everything**

Run: `dotnet test Scrapyard.sln` and
`dotnet run --project projects/ContentSchema -- --check`
Expected: all pass, both schemas verified.

- [ ] **Step 6: Commit the code, then the documents**

`feat(spawning)!: count a structure's Yaw from its own facing`, with the footer
`BREAKING CHANGE: Yaw on a structure no longer counts from the main grid's
forward where the prefab has a cockpit or Remote Control.`

The Design's text on `Yaw` (314–321), the warning on several controls (389–391)
and the last point of the piece frame (396) say the new rule and why it
changed; `Content-XML.md` (81–85) separates the structure's `Yaw` from the
pin's. Commit as `docs(content)`.

### Task 2: The conversion

In `D:\Modding\SpaceEngineers\SY-Content`.

**Files:**
- Modify: `tools/prefab_measure.py` (`measure`), `tools/convert.py`
  (`facing`, the heads of the files), `tools/corrections.py` (`FACING`),
  `tools/tests/test_convert.py`, `tools/tests/test_prefab_measure.py`,
  `tools/tests/test_compare_measures.py` (line 22: Fence #02 is oriented by its
  Remote Control now),
  `docs/pieces.md`, `docs/2026-12-23-conversion-design.md` (line 128)
- Regenerate: `Content/`, with `Scrapyard.xsd` from the example mod

- [ ] **Step 1: Keep the measures of today**

From the unchanged script, write `measure(...).text(name)` of all 206
pieces, turned as `corrections.py` says, to the scratchpad.

- [ ] **Step 2: Write the failing tests**

- `test_prefab_measure`: `measure(prefab, yaw=0)` is `measure(prefab)` for
  Rail Ballast 2A, whose control stands otherwise than its grid; `yaw=90`
  there is the same as `up=(0, 0, -1)` and `forward=(0, 1, 0)` up to the
  line `oriented by:`. The test of the fence compares without that line as well.
- `test_facing`: Scav #01 has `Up` and `Forward`; all others but
  Flatliner #02 have a `Yaw` of 90, −90 or 180. The two checks that are there
  stay: exactly 90 for the three fences, and Scav #01 stands as the engine would
  stand it anyway.
- `test_a_yaw_that_would_lay_a_piece_down_is_refused` goes: a `Yaw` keeps
  the piece's own up, so it can't do that any more. The check in `facing()` goes too.

- [ ] **Step 3: Change `measure()` and `FACING`**

`measure()` turns the rotation it takes without a `Yaw`. The new values,
worked out from today's measures:

| Value | Pieces |
|---|---|
| 90 | Fence #01–#03; WRK-64 Rusty Crane #02; Tractor and Cultivator; Rail Ballast 2A–2D, 3A–3D; Rail Station Benches 01–04; Rail Bridge 1A–1C |
| −90 | FlyBy Knight #01; Rust and Ready #01, #02 |
| 180 | Antonio Vanderas #01–#03; Beetle #01; Combine Harvester 02, 03; KCLang Truck #01–#03; Locust Recon Buggy #02; M8 Collie Pickup #01, #03; Rush Jeep #01; Rust and Ready #03; Skuda #01–#03; Tom Cruiser #01, #02 |
| `Up` and `Forward` | Flatliner #02 (as now: a `Yaw` can't stand it up); Scav #01 (`Up` (0, 1, 0), `Forward` (0, 0, −1): its two Remote Controls disagree) |

The comments in `corrections.py` on what a yaw counts from (line 12) and on the
pieces built on another side (line 37) are corrected with it.

The head of `Vehicles.xml` explains it as: left alone, the engine takes the
facing from the cockpit or Remote Control. `Yaw` turns the piece from there,
in degrees, clockwise from above, so 180 turns it round. Where the piece lies
on its side, or its controls disagree, `Up` and `Forward` name the two
directions on the main grid's axes instead. The other three heads point to it.

- [ ] **Step 4: Compare**

Write the content and the measures of all 206 pieces again.
Expected: against step 1 only `oriented by:` lines differ, and only for the
42 pieces with a `Yaw`: Flatliner #02 and Scav #01 stay `Override`. `git diff Content` shows `Yaw`, `Up`,
`Forward`, comments and the schema, and no other attribute.

- [ ] **Step 5: Run the tests, commit the code with the content, then the documents**

`feat(content): turn pieces from their own facing`; `docs(content)`.

### Task 3: In the game

- [ ] The full suite: `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590`.
  Expected: `RESULT: passed`.
- [ ] The full content check of the conversion with `tools/Check-Content.ps1`
  and the committed `accepted.txt`. Expected: `RESULT: passed`, no new warning.
- [ ] `tools/compare_measures.py` on its `Measures.txt` and `Pieces.txt`.
  Expected: 0 differences. Its `Measures.txt` differs from that of the last
  run of part 1 (`check5`) in 42 `oriented by:` lines only.
- [ ] Note the result and the run ids in the implementation notes and the
  handoff. Hendrik needs no new flight, as no piece stands differently.

Then one Opus review over the three tasks and the closing Fable review of
the plan.
