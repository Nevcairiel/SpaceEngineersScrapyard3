# Phase 11: find the aimed block as the welder does

**22 December 2026 · Approved by Hendrik. Requested after part 5 of the
[offline checks](2026-12-15-phase-11-handoff.md#3-display-input-ground-and-loot).**
Based on `f3d8c98`. Follow the
[working agreement](2026-12-15-phase-11-handoff.md#working-agreement).

## Problem

Loot often answers "Ambiguous or missing block. Aim at a clear face." on
clear hits, for example on the ports of cargo containers and on the
half-built stand of the crane. Measure and Ground use the same lookup. They
go on without the block and only leave its cell out of the report.

`SelectionWorld.BlockAt` takes the block in the cell 1 cm behind the hit and
then rejects it in two cases:

- **A neighbour is close.** The box of another block with a model of its own
  lies within 2 cm of the hit. The box is aligned with the world axes, so on
  a tilted grid it is larger than the block and covers much of the next one.
  Builds on a planet are usually tilted. For wheels the limit is a whole
  cell more. This made 44,389 of the 54,895 refusals below.
- **The game's exact intersection disagrees.** For armour it compares the
  visible model, which can lie more than 2 cm from the collision shape. For
  blocks such as containers it moves the hit 10 cm along one grid axis and
  can then land in the next block.

Measured on the dev server, with tilted grids in the air and random rays,
against the cells of the physics shape that was hit:

| Scene | Hits | Rule | Right | Refused | Wrong |
| --- | ---: | --- | ---: | ---: | ---: |
| Four walls, 192 blocks each | 31,718 | now | 14,297 | 17,421 | 0 |
| | | new | 31,718 | 0 | 0 |
| Nine example prefabs | 61,672 | now | 24,182 | 37,474 | 16 |
| | | new | 61,484 | 0 | 188 |

- The walls are small containers, half-built containers, a mix with
  programmable blocks, and armour. Ports were not counted apart.
- **"Right" is weaker on merged shapes.** The game merges the box shapes of
  neighbours. There "right" only means a block within the merged shape. That
  concerns most hits on the walls and 7,409 on the prefabs. But every hit on
  the walls and all but 190 on the prefabs also lay within 2 cm of the block
  that the new rule gave.
- **Blocks with an inventory** whose shape is theirs alone were hit 1,335
  times. The new rule named all of them, the present one refused 510.
- **The wrong ones** are mostly armour slopes, panels and railings. In five
  a passenger bench on the truck was named for the armour beside it.
- **Two more prefabs** ran with the new rule only. The Feed Trough had none
  wrong in 4,375 hits. The Wheelbarrow had 342 wrong in 5,758. Its thin neon
  tubes lie on the surface of other blocks.
- The walk up the parents below came after these runs. Task 1 repeats them.

## Design

Use the rule by which the game's own welder and grinder find a block with
collision, read in `MyDrillSensorRayCast` and `MyCasterComponent`:

1. Go 5 mm from the hit into the surface, against its normal.
2. Convert the point to cells of the grid.
3. `FixTargetCube` gives that cell, or the nearest occupied one around it if
   the cell is empty.

There is no test for close neighbours and no exact intersection. Until now
the tool left out a block that it could not confirm. This gives that up, for
Loot and for the cell in a Measure report: the nearest block counts.

**Moving parts.** Door leaves are physics bodies of their own. By its model
bounds an open leaf can reach into the next block's cell, which has not been
tried in the game. So go up from the hit entity to the first block, and take
that. Today only the block's own body counts. A grid of one block keeps its
shortcut.

**Limits**

- A tyre is larger than the cells of its block. Where it reaches into a cell
  beside it, the tool can name the block there. This concerns only wheels
  that share a grid with other blocks. Wheels on suspensions are a grid of
  their own.
- Blocks without collision, such as cameras, sensors, control panels and
  many interior lights, let the ray through. The tool then names the block
  behind. Today it usually refuses there. So Inspect on a control panel that
  sits on a container copies the container.
- The lookup gives nothing only if no cell around the point is occupied.
  None of the 103,523 hits did that.

**Not chosen**

- Refusing a hit within 2 cm of the model box of another wheel. In the trial
  that refused 202 hits, of which the rule above had 201 right, and one of
  them was a block with an inventory.
- Keeping the neighbour test with boxes in the grid's axes. Neighbours
  touch, so it would still refuse a rim of 2 cm around every face, and more
  where a model reaches past its cells.
- Reading the physics shape itself. It would be right more often on slopes,
  but the game does not open it to mod scripts.

## Change

- `Game/Authoring/GridSnapshot.cs`
  - `internal static IMySlimBlock BlockAt(IMyCubeGrid grid,
    List<IMySlimBlock> blocks, IHitInfo hit)` follows the design.
    `IMyCubeGrid` has `FixTargetCube`. Use
    `PositionComp.WorldMatrixNormalizedInv` as the game does. It must stay
    on the main thread, as `FixTargetCube` sorts in static lists.
  - `Snapshot` loses `start` and `end`, which only `BlockAt` used. Its
    comment on the exact block changes with the rule.
- `Game/Authoring/SelectionWorld.cs` and `LootRead.cs`: the calls. The
  message stays, as it can still appear.
- `Engine/Authoring/SelectionRay.cs`: remove `Competes` and its unit test.
  Nothing else uses it.

## Task 1: the lookup

Write the tests first and see them fail on the present code.

- **In game, `LiveSelectionTest.CheckFaces`.** A static large grid, tilted
  against all world axes, in the air. Its front is a wall of 5 × 5 cells of
  small containers, programmable blocks and small containers built to 0.4,
  mixed so that each kind has neighbours of its own and of the other kinds.
  Behind it is a second layer of armour. For each of the nine inner cells
  aim at the centre of the face and at four points 0.4 cells from it, once
  along the normal and once 30° off it. Work out the expected cell from the
  aim. Require that the hit lies within 2 cm of it and in its front half, so
  that the test does not depend on the lookup. If a ray meets a gap of a
  half-built model and hits another cell, move the aim point, but leave no
  kind of block out. Require:
  - `SelectionWorld.Pick` gives that cell and block in the group.
  - Loot Preview captures, with that cell as `Hit.Min`.
  - Loot Inspect captures the containers and says "Aim at an inventory
    block." on programmable blocks.
- **In game, a door leaf,** on a grid like that: an open large `Door` and
  beside it a thin block, such as an armour panel on the far side of its
  cell. By the model bounds the leaf reaches 23 cm into that cell. Aim at
  its edge. Require that the hit is neither the grid nor the door itself,
  that `FixTargetCube` alone names the neighbour and that the lookup gives
  the door. If the game offers no such spot, keep the walk up the parents
  and say in the result that no test covers it.
- **In game, `CheckNeighbour`,** which holds the present refusals:
  - `x == 0` hits the outer face of the armour block beside the wheel, 26 cm
    clear of the wheel's model box. Measure now gives that block and its
    cell. Loot Inspect says "Aim at an inventory block.", Preview captures.
  - `x == 0.55`, instead of `0.45`, hits the tyre above an empty cell whose
    nearest block is the wheel. Measure gives the wheel, Preview captures
    with the wheel's cell, and Inspect says "Aim at an inventory block."
- **In game, `CheckDelivery`.** Its `gridOnly` parent now has a block, so
  `MeasureDelivery` drops the condition `From.Cell == null`, on which the
  trial failed. `MeasureWireTests` still covers a parent without a cell.
- **In game, unchanged:** `CheckLootSurvey`, `CheckWheels` and the other
  selection checks.

Break these on purpose, one at a time in a scratch clone, and see a test
fail: the present lookup, the plain cell without `FixTargetCube`, and, if
the door test exists, only the hit entity itself instead of its parents.

Build with 0 warnings. Run all unit tests, commit, then run the full suite
with `..\SY-Phase11-Work\ProjectReviewFixes\fullsuite.sh` on that commit. It
must end without a failed case or a Scrapyard error in the log. Adapt the
probe in `..\SY-Phase11-Work\Task16\BlockPicking` to the new signature, run
it on the committed code and compare it with the table.

A fresh Opus reviewer checks the result with the run output, the result file
with its run id and the log excerpts.

## Task 2: a new candidate

Install the new core in `SY11ReviewCore` and `SY11PickPlainCore`, after
comparing the installed files with the recorded ones. Keep a copy of the
cores before and record new hashes. The timing copy `SY11PickCore` stays on
`38263c9`. The new lookup drops the model intersection and the loop over all
boxes, so the timings are not repeated.

### Player checks

These replace part 5 of the sheet.

1. **SY11 Pick Check Local.** Run `/sy settings reset Logging.Debug`, as
   debug is still on there. In Loot / Inspect click ten different containers
   in the container tower's wall, some at the centre, some near an edge and
   some on a port. Every click copies the container's selector.
2. **SY11 Project Review Local.** Paste the Tower Crane. In Preview click
   its container, also on the ports, and the half-built stand. Every click
   scans.
3. **The limits.** Paste the Wheelbarrow and click around its wheel and on
   its neon tubes in Preview. Every click scans. The tool may name the block
   beside the wheel or beneath a tube, which is a known limit. Then place a
   large cargo container with a control panel on it. Inspect on the panel
   copies the container.

The earlier Measure, Ground and Loot results stand. The grid, the reference
and the placement do not depend on the block.

## Documents

Commit apart from the code:

- Implementation notes: "Picking and frames", "Grid selection after the
  player check" and "Cells in a dense wall".
- `Scrapyard-Reimplementation-Design.md`: "From a grid to a piece", which
  asks for a confirmed block.
- `Content-XML.md`: the sentence on an ambiguous hit, and that a block
  without collision gives the one behind it.
- The handoff and part 5 of the sheet.
