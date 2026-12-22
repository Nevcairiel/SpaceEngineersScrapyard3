# Phase 11: keep the facing of a copied piece

**22 December 2026 · Fix requested by Hendrik after the player check of
the [suggested definitions](2026-12-22-phase-11-apply-suggested-frame.md).**
Based on `82479cd`. Follow the
[working agreement](2026-12-15-phase-11-handoff.md#working-agreement).

## Problem

Hangar #01, Water Tower #01 and the Feed Trough take their facing from a
Remote Control. The rule set `StripLegacyHelpers` removes it on spawning,
so a copy of a spawned piece has none. Fence #01 has its own facing
through `Yaw` and is not affected. Applying the definition to that copy uses the
definition's pivot and rules, but looks for the facing on the build, finds
nothing and takes the grid's own axes. The pin is a quarter turn off. The
warning "Axes 90 deg off. Check a tracked copy." is right, but the author
has nothing to correct it with. The typed `as` does the same.

## Design

When a definition is applied to a build, use the facing measured with that
definition's prefab if all of these hold:

- Processing removes the block which the prefab takes its facing from.
- The block which the build would take its facing from is not one that
  processing removes. The helper is gone, or was never there.
- The build's main grid matches the processed one in block count, grid
  size and bounds. These are the conditions under which `FrameCheck`
  compares the two at all.

Everything else stays: a build with its helper uses it, `Up` and `Forward`
on the structure win, and a build that does not match keeps the warning.
The suggestion then says "Axes 90 deg." and applying it removes the line.

**Not chosen.** Hiding the warning would leave the wrong pin. Trusting the
saved facing for every named build would ignore the controls of an
original that changed since its prefab was saved.

**Known limit.** Count, size and bounds cannot prove that two builds are
the same. A rebuilt grid that passes them gets the facing of the saved
prefab, which is also how that definition spawns.

## Change

- `PieceMeasure.FacingRemoved`, internal like `FileMain`: set in
  `PieceMeasurer.Rotation` when the picked block is in `Removed` of its
  grid.
- `GridMeasure.Matches(GridMeasure other)`, internal: the comparison of count, size
  and bounds from `FrameCheck.CompareFile`, which then calls it.
- `PieceMeasurer.Rotation`, live only, after the pick: `structure.Piece` is
  the measured prefab of a named definition and null for a plain build. If
  the conditions hold, return the facing of `Piece.Grids[FileMain]` turned
  into the build: `Transpose(ToPiece.GetOrientation())` times
  `RotationOf` the build's main grid. No
  "equally good controls" warning then, as they were not used.
- `LivePiece.SupportPoint` measures the original again, without removal,
  to find the point for the gravity direction. That second measure can
  decide otherwise than the first: with another helper left it no longer
  matches, and with a helper in place of a missing block it wrongly does.
  `Live` therefore gets an optional `MatrixD? rotation`, and
  `SupportPoint` passes `World.GetOrientation()`, the first measure's
  rotation.

## Tests

Write them first and see them fail.

- `LiveFrameTests`, host and guest, for a parent and a child: a prefab
  with a sideways Remote Control that processing removes, measured from a
  copy without it. The suggestion names the axes. After `as` there is no
  warning, `ToPiece` equals the definition's, and the pin equals the pin
  of the same build with its Remote Control. With and without a pivot.
- Also with a rotated grid in the world and in the prefab file.
- The three parts of `Matches` one at a time: a block more inside the same
  bounds, a block moved so that only the bounds differ, and the other grid
  size. The warning stays, as today.
- A copy whose Remote Control was turned keeps its own facing. So does one
  whose prefab keeps the control.
- A remaining seat that faces another way does not decide.
- The control on another grid than the main grid.
- `GravityPoint` with a pivot and automatic placement equals that of the
  build with its Remote Control: with another helper left, and with the
  control turned and an inner armour block missing.
- In game, `OriginalFrames.Compare`: strip Hangar #01, Water Tower #01 and
  the Feed Trough, name them and require no difference and the saved pose.
  So far a stripped build was allowed to differ. Fence #01 must pass
  before and after the fix.
- `SuggestedFrameTests`: Shift + LMB on such a copy clears the line.

Break each condition on purpose with `mutate.py`. Run all unit tests, then
the full suite with `fullsuite.sh`. A fresh Opus reviewer reads this plan
and another one the result. Update the author guide, the notes, the
handoff and the roadmap, then the test world's core and its check sheet.
