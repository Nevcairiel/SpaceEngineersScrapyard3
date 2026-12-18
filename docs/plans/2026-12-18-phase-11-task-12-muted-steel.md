# Phase 11, Task 12 follow-up — Muted steel meter HUD

Plan for approval, 18 December 2026. Start from `70cdcc4` on master.
Hendrik chose the muted steel mockup for the upper-right meter HUD.
Preserve the layout, font, controls, wording, opacity and timers.

## Palette

Use the mockup's RGB values. Only the background is translucent.

| Panel element | Color |
| --- | --- |
| Strip, details and feedback backgrounds | `#22292D`, alpha 232 of 255 |
| Ruler and short top line | `#98A6AD` |
| Left-click hint and pending actions | `#C3CDD1` |
| Headings, right-click instructions, placement modes, names and values | `#ECF0F1` |
| Left bars beside the heading and placement values | `#89989E` |
| Parent label and bar | `#BBE9F6` |
| Measured label, bar and remaining-time line | `#E0C396` |
| Owner label, missing parent and warnings | `#FFCB6A` |
| Sent to clipboard | `#CCE6CE` |
| Handheld errors, including the compact fallback | `#FF8982` |

Reference and As follow their role. Keep the owner name off-white.
Match other bars to their labels. Keep the brighter projected text,
outlines and typed command alerts unchanged for visibility against
the world. Leave the tool model, textures and other HUDs alone.

## Implementation and checks

1. Define named colors for the meter in Engine. Use them in
   `MeasurePanel`, `MeasureLayout` and `ToolHud`. Keep the existing
   colors used by `MeasureHud` and `CommandClient` independent.
   Pass the panel background to `HudPanel`. Let a row override its
   bar color independently of its label, defaulting to the label
   color. Preserve draw order, bounds, caching and draw counts.
2. Test the colors of controls and details in both modes, all three
   placements, pending states, warnings, copy, wrapped and compact
   errors. Check the same details after unequip. Compare simulated
   draw calls with build 19 at 1920 × 1080 and 3440 × 1440 at 100%.
   Check for unintended changes to projected labels and chat alerts.
   Exercise a deliberate color regression in scratch.
3. Run the [full suite and evidence checks](2026-12-15-phase-11-handoff.md#evidence-and-player-testing)
   and obtain independent result review. In SY11 Motion Local check
   readability against bright terrain and shadow, the parent and
   child distinction, warnings and timed feedback. Record any gaps.
   Update the guide, notes and handoff. Follow the [working agreement](2026-12-15-phase-11-handoff.md#working-agreement)
   for approval and separate commits. Keep publication separate.
