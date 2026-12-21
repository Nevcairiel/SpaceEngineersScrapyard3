# Phase 11 Task 16 — Shorter Measure clipboard XML

**21 December 2026 · Proposed amendment to [Task 16](2026-12-21-phase-11-task-16-acceptance.md).**
Hendrik asked about millimetre precision and wanted to finish the
replay first. The replay used the original exporter in `3921e89`.
Obtain approval for this change and commit the reviewed plan before
implementation under the [working agreement](2026-12-15-phase-11-handoff.md#working-agreement).

## What the replay established

Hendrik confirmed switching, the floor wheelbarrow’s Fixed result,
remapped Reload and a second Fixed truck pin after moving and turning
the truck. Only the direct truck pin changed in the disposable example.
The stock client loaded the change with zero content errors or warnings.
Hendrik saw the expected pose, no clipping or unexpected movement and
another Fixed result. Astra independently checked the replay.

- Truck 2 and the settled Hangar B paste differed by 0.305710 mm in
  3D and 0.000039° in heading. These differences include physics and
  measurement. The separate seed 110 planner run on synthetic flat
  terrain differed from Truck 2 by 0.000414 mm before physics.
- Keep `..\SY-Phase11-Work\Task16\Local` as the original evidence,
  including the player XML, one-slot diff, logs and preflight results.
  No exact real-site pre-physics measurement was captured. Duplicate
  grant refusal and clearing the selection on reload still need explicit
  observations.

## Proposed clipboard behaviour

Change only the `<Pinned>` text copied by Measure, whether requested
through chat or the tool. This is a narrow exception to the [Task 7
formatting rule](2026-12-15-phase-11-task-7-relative-placement.md#4-write-xml-the-loader-can-read).
Keep the existing exact export and all its refusal checks. Hendrik
chose four decimal places for directions with a maximum rotation
error of 0.005°. Try these limits for a shorter clipboard candidate.

| Field | Maximum decimal places |
| --- | --- |
| Fixed XYZ and Ground XZ offsets in metres | 3 |
| Fixed Forward and Up components | 4 |
| Ground yaw in degrees | 4 |

Use nearest rounding with midpoint ties to even. Omit fractional
trailing zeros and print signed zero as `0`. Wrap 360° to 0°.
Retain the existing XML layout and invariant decimal notation.
Ordinary rounding gives Truck 2 exact cardinal axes without a separate
snapping rule. Its expected clipboard text is

```xml
<Pinned>
  <Offset x="-3.086" y="2.5" z="9.146" />
  <Forward x="-1" y="0" z="0" />
  <Up x="0" y="1" z="0" />
</Pinned>
```

The floor wheelbarrow retains its tilt.

```xml
<Pinned>
  <Offset x="0.015" y="2.386" z="4.991" />
  <Forward x="1" y="0" z="0.0061" />
  <Up x="0.0011" y="0.9823" z="-0.1872" />
</Pinned>
```

Of the four recorded pastes, the largest estimated rotation change
was 0.003935° for the wheelbarrow. At the proposed 0.005° limit,
rotation alone can move a point 10 m from the pivot by up to 0.873 mm.
This displacement grows with distance and adds to any offset error.

## Implementation and safeguards

- In `Engine/Authoring/PinXml.cs` add a clipboard formatter for
  an already successful exact export and its original `Measurement`.
  Round from the measurement, validate through the existing content
  reader and planner, and compare with the original doubles. Reuse
  the existing checks. Never let rounding rescue a rejected input.
- Require at most 1 mm error per stored offset component. Keep the
  existing `1e-5` heading direction tolerance for Ground yaw.
- For the shorter Fixed text only, replace Task 16’s per-axis vector
  comparison with a limit of 0.005° on the total rotation between
  the measured frame and the frame reconstructed by `PlanJob.Local`.
  Compute the shortest rotation using all three orthonormal axes.
  Checking Forward and Up individually can miss a combined error.
  Reject non-finite results.
- Also require the shortest change in local `PlanJob.PinnedTurn` to
  be at most 0.005°. Reject a switch between Forward and Up near
  vertical. Keep Task 7’s exact vector and ancestor-aware checks
  unchanged. A live measurement cannot guarantee heading through
  an unknown parent chain.
- If any check fails or the candidate is no shorter, return the whole
  exact XML. Keep `PinXml.Number` exact, including its use in
  `GroundOffset`. Keep the typed placement and its exact XML together.
- In `Engine/Authoring/MeasureClient.cs` use the chosen text at the
  existing guarded copy for exportable pairs only. Preserve the final
  permission and revision checks, one write, feedback and retry.
  Leave measurement data, previews, wire format, server validation,
  planner, schemas, examples and the separate Ground tool unchanged.

## Verification and return to acceptance

1. Start with failing clipboard cases in
   `projects/ScrapyardUnitTests/Authoring/MeasureDeliveryTests.cs`.
   Check host and simulated guest, chat and tool, both modes, the
   recorded poses, negative and tiny values, half steps, wrap, locale,
   no exponents or negative zero, and exact fallback. Check cancellation,
   refusal and a newer copy. Preserve the existing exact-float tests in
   `MeasurementTests.cs` and `GroundOffsetTests.cs`.
2. Reload the actual clipboard text in `PinRoundTripTests.cs` or a
   focused fixture alongside it. Compare placements including a child
   pin, offset limits, the near-vertical heading boundary and yaw wrap.
   Verify both examples above. Exercise rotations on both sides of
   0.005°, including a combined rotation whose individual Forward and
   Up errors pass. Check heading across 0° and near vertical, including
   the existing `0.04999998` case. Require the complete exact XML when
   four decimals would change the heading branch or exceed either limit.
   In scratch deliberately break the precision gate and the fallback
   and show the tests catch each change. Keep C# 6 and LF.
3. Freeze a new candidate. Recheck both schemas and run the [full
   isolated suite](2026-12-15-phase-11-handoff.md#evidence-and-player-testing),
   including `pin-export`. Record both run IDs, reports and logs.
   Repeat affected stock checks on a fresh disposable copy, including
   real Fixed and Ground pastes and replay of the shorter truck pin.
   Get approval for the new disposable slot edit. Keep the original
   results separately. Resume the remaining Task 16 checks on this
   candidate. Workshop approval stays separate.
4. Obtain fresh Astra result reviews and rechecks. Seek code commit
   approval first, then update the [author guide](../Content-XML.md#measure-an-original-build),
   [design](../Scrapyard-Reimplementation-Design.md), [implementation
   notes](../Scrapyard-Implementation-Notes.md) and [handoff](2026-12-15-phase-11-handoff.md).
   Review and approve documentation separately.
