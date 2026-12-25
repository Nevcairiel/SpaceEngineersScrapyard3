# A line goes on without its first piece: Implementation Plan

**25 December 2026 · Direction chosen by Hendrik, second piece of Phase 12, part 3.
Reviewed by Opus and Fable, approved by Hendrik and built on 25 December 2026.**
See the [results](#results).

**Goal:** A line that starts at an `Offset` is no longer dropped whole when its first piece finds no
room. Its later pieces are tried at the places they would have had.

**Architecture:** Only `PlanJob` changes. It works out the heading and the level footprint of the first
piece before that piece is tried, and counts the later places from there, whether it stands or not.

**Spec:** this document. It changes the section *Line* of the
[design](../Scrapyard-Reimplementation-Design.md).

## Why

In the clusters of one content check of part 2, 41 pieces of track were missing. For 18 the ground of
their own was too uneven, and 23 were never tried, as the first piece of their line had failed. A later piece that
fails only leaves a hole. The same applies to the pipelines.

## What Hendrik decided

- **The line goes on.** Each later piece keeps its one place and its one try. The engine searches for
  nothing, turns nothing and adds no piece beyond the `Count` rolled.
- **`Required="true"` on such a line means that at least one piece of it stands,** whichever that is.
- There is no new setting in the XML.

## What the plan settles

| Question | Here |
|---|---|
| Lines by `Distance` | As today: without a first piece there is no line. It had 8 tries, and without a spot found there is nowhere to count from. Such a line also still goes when its first piece loses a required slot of its own |
| Lines on an anchor | As today. The first piece is the anchor |
| A first piece that stands and then loses a required slot of its own | It is taken out alone, like any later piece, and the others stay |
| Where the later pieces stand | Exactly where they would with the first piece there: same heading, and the first one's level length and `Gap` counted |
| What the plan calls the pieces | A piece at a later place is `LineNext`, also if it is the first that stands. `LineFirst` is only the one at the `Offset`. `PlannedPiece.Line` is the index of the first piece *that stands* |
| Room | A later piece may still not overlap the line's parent, also when no first piece stands. Only the one at the `Offset` may, as its author put it there |
| The reason when nothing of the line stands | That of the first piece, so the message of a rejected site stays as it is. Every dropped piece has its own reason; "its line was not started" is left for lines by `Distance` |
| Random numbers | The heading and the gaps are drawn as if the first piece stood. So a plan changes only where a line lost its first piece, and there from that point on. A seed noted down for such a cluster gives another plan than before |

## Global constraints

- C# 6, `Engine` imports only `System`, `VRageMath` and `Scrapyard.Engine`. LF. Unit tests pass at each commit.
- A cluster in which every first piece of a line by `Offset` stands gets the same plan from the same seed as before.
- No change to saves, settings or the elements of the XML. Texts of the schema change, so all
  three copies of `Scrapyard.xsd` (core, example mod, SY-Content) are written again.

## Review focus

1. The first that stands is taken out later for its own required slot: every `Line` that named it has to
   name the next one that stands, and those behind it move up.
2. Nothing of a `Required` line stands: the owner is taken back, or the site rejected, with everything
   dropped under it, exactly as before.
3. A line pointed into its parent, whose first piece fails: no later piece may overlap the parent.
4. A line of one piece, and one whose later pieces all rolled "nothing": without the first there is no line.
5. A nested line: the first piece fails, and the pieces that stand carry lines of their own.

---

### Task 1: The planner

**Files:**
- Modify: `Engine/Planning/PlanJob.Line.cs`, `PlanJob.cs` (comment in `PlaceSlots`), `ClusterPlan.cs`
  (the comments of `Line` and `LineByOffset`), `PlanJob.Spacing.cs` (comments)
- Modify: `ScrapyardTests/Tests/PlanChecker.cs`
- Modify: `Engine/Content/Schema/ContentSchema.Placements.cs`, `Scrapyard.xsd` of the core and the example mod
- Test: `ScrapyardUnitTests/Planning/PlanJobLineTests.cs`, `PlanCheckerTests.cs`
- Documents: the design (*Line*, `Required`, the planning steps, and in *Theme* "Only the first
  piece must exist, as in every line"), `Content-XML.md` where it describes lines, the implementation notes on planning

- [ ] **Step 1: Failing tests in `PlanJobLineTests`,** each also through `PlanChecker.Check`

- `WithoutGroundForItsFirstPieceALineAtAnOffsetGoesOn`: five panels, uneven ground only under the
  first. Four stand, at the same spots and headings as with level ground, kinds all `LineNext`, `Line`
  of all is the index of the second panel. One is dropped with "height variation …".
- `WithAGapAndARandomHeadingTheOthersStandWhereTheyWould`: `Gap="1-3"`, no `Yaw`. Same comparison.
- `ALineAtAnOffsetOfWhichNothingStandsIsNotThere`, for `required` false and true: uneven ground under the
  first, and the others in the hall, their parent. False: each is dropped with its own reason. True: the site is
  rejected with "height variation …", the reason of the first, not with "it overlaps T/Hall".
- `ARequiredLineAtAnOffsetIsContentWithOneLaterPiece`: ground only under the fourth. Planned, one panel.
- `UnderAPieceARequiredLineWithoutAnyGroundTakesThatPieceBack`: the line belongs to a scattered piece.
- `ALineAtAnOffsetWithoutItsFirstPieceStaysOutOfItsParent`: the line of
  `PointedIntoItsParentItLosesThePanelsThatWouldOverlapIt` with uneven ground under the first panel. The same
  later panels stand as in that test.
- `AFirstPieceThatLosesItsRequiredSlotLeavesTheOthersOfALineAtAnOffset`. The existing tests for
  this case are split: by `Distance` they keep what they say today.
- `TheNextPieceTakesOverTheLineWhenItsFirstIsTakenOut`: the first two of five are taken out, one by one, for
  their required slots, and others stand behind. All `Line` name the third, and so on in a nested line.
- `LinesOnTheLaterPiecesStandTooWhenTheFirstPieceDoesNot`: the first piece fails for its ground, the others
  carry lines by `Offset` of their own, and one of those loses its first piece too. Each `Parent` and `Line` is right.
- `ALineOfOnePieceWithoutGroundIsNotThere`, and the same with later pieces that all rolled "nothing".

`WithoutGroundForItsFirstPieceThereIsNoLine` (by `Distance`) stays as it is.

- [ ] **Step 2: The planner**

`LineFirstAt` gives back the spot and the heading also when the piece doesn't stand. `LineRest` takes the
first piece's structure, spot and heading in place of its index, and names the first that stands in
`Line`. `LineSlots` drops the whole line for a first piece's required slot only if the line has a
`Distance`. `TakeOut` needs no change: the line's next piece stands right behind the one taken out and moves
to its index, which every `Line` names already. The test holds that, and a comment says it. If nothing
of a line by `Offset` stands at the end, `_reason` is that of its first piece.

- [ ] **Step 3: `PlanChecker`**

- For the first standing piece of a line by `Offset`, `KindOf` takes both kinds. `LineFirst` is held to
  `LineFirstAt` as today, so `ALineWhoseFirstPieceIsNotAtItsOffsetIsFound` keeps its message.
- `LineNext` that names itself needs a line by `Offset` and a dropped piece of the same slot and parent. Its
  pivot lies on the straight line from the `Offset` along the direction, ahead of the `Offset`; how
  far ahead the plan can't say without the first piece. Its heading is held to the slot as in `LineFirstAt`,
  but a facing one faces the parent from the `Offset`, not from where it stands. A test with `FaceParent`
  goes through the checker, and tests in `PlanCheckerTests` break each rule once.
- The mixed random plans of `PlanJobMixedTests` must meet the new case at least 50 times on the furrowed ground.
  With its 200 seeds it is 44, as the furrows begin 32 m out: take more seeds for that case.

- [ ] **Step 4: The texts and documents**

Schema: at the `Offset` of a `Line`, that the pieces after the first are tried also without it; at
`Required`, that one piece of the slot is enough. Write both schemas. The design's *Line*: "If the first piece
can't be placed", "`Required` on a line slot" and "if it is the first piece's, the whole line goes".

- [ ] **Step 5: Unit tests, `Test-RunChecks.ps1`, commit**

`feat(spawning): let a line go on without its first piece`

### Task 2: In the game and in the converted mod

**Files (SY-Content):** `Scrapyard.xsd`, `tools/accepted.txt`, `docs/themes.md` (*For part 3*), comments in the
XML that say what a line does

- [ ] **Step 1:** The suite once at the origin. Only pure planning changed, which behaves alike far out
  and with a damaged table.
- [ ] **Step 2:** The content check once, with the steps `load,places,pieces,themes,clusters`. Against `Whole3`:
  "its line was not started" appears for no track and no pipe. In `Themes.txt` only Trains and Pipeline
  differ, and there "no room" of the track and of `PipeRun` falls. In `Clusters.txt` the check picks later
  clusters by what stood before, so only those with the same theme, seed and place are compared.
- [ ] **Step 3:** Set the bounds and reasons of the 8 lines about track and pipes in `accepted.txt` anew,
  5 points over what was found. If only that file changes, judge the results of the run again. Don't repeat it.
- [ ] **Step 4:** `compare_themes.py`: 0 differences, as nothing is rolled in another way. Commit
  `feat(content): take lines that go on past bad ground`.

### Closing

An Opus review of both tasks together, the closing Fable review, then one `docs` commit: results, status,
roadmap and handoff.

## Results

**25 December 2026.** Both tasks are built: here `fad427a`, `7576098` and `38222c5`, and in SY-Content `afba50d`
and `f107bfd`.

- **Unit tests:** 5,661 pass, and 105 Python tests in SY-Content.
- **In-game suite:** 52 of 52 at the origin (`2026-12-25T21:48:35`), on `fad427a`. After that only the
  plan checker and unit tests changed.
- **Content check** (`2026-12-25T21:49:16`): the run ended with `RESULT: failed`, with two findings that were not
  accepted. A Flatliner leans by 15.3° where 15° is the limit, and a helicopter tipped over where it had stood
  still in two earlier runs. Both are loose wrecks, and accepted with their reasons. Judged again, the same
  results have no finding that isn't accepted.
- **What came of it:** no track and no pipe is left out untried any more. In 1000 jobs of each theme 421 of 966
  pieces of track stood instead of 384, and 1950 of 2996 pipes instead of 1872. That is a tenth and a
  twenty-fifth more, less than the 23 untried pieces of 41 promised: where the ground is too uneven for the first
  piece, it mostly is for the next ones too. Only Trains and Pipeline changed.
- **Reviews:** Opus and Fable found nothing critical or major. Their small points were corrected, among them a gap
  in the plan checker, which didn't notice a line that is split.
