# Phase 11, Task 12 follow-up — Use Parent consistently

Plan for approval, 18 December 2026. Start from `56ab570` on master.
Keep the pending build 18 documents separate from the plan commit.

## What changes

- Replace `/sy measure from` with `/sy measure parent`, including
  `/sy measure parent as "ScrapyardExample/(NPC-SY) Hangar #01"`.
  Change the keyword and example in the command catalogue. Use the
  existing parser unchanged. Remove the old selector entirely, with
  no alias, migration message or special case. Unknown selectors
  follow the normal syntax error path. Keep case-insensitive options
  and existing quoting rules. Quote a structure named `"parent"`
  after `as` because `parent` becomes a keyword. Never rewrite ID text.
  A rejected command must leave the parent and clipboard intact.
- Use **Select Parent Grid** opposite **Measure Child Grid**. Show
  **[LMB] Set parent**, **[RMB] Parent**, **Parent** in the details
  and **[P] Parent** on the grid. Keep **Measured** and **[M] Measured**.
  Use natural wording in messages, such as “Select a parent first.”
  and “Pick a child outside the parent's group.”
- Update missing and lost selection messages, frame warnings,
  measure-only reports, chat replies, recovery commands, generated
  help and preview fallbacks. Check both the HUD and chat versions
  of frame advice. Suggest commands only when the exact text parses
  back to the intended structure ID. Keep the existing safe fallback.
- Update current instructions in the guide, design, implementation
  notes and handoff. Preserve historical observations and prior plans.
  Keep internal action values, protocol, XML, player-supplied names,
  selection, placement, controls and timers unchanged.

## Verification

1. Cover plain and named selection, quoted IDs, mixed case, missing
   arguments, help and suggested commands. Verify the old plain and
   named forms fail like other unknown selectors. Test `as "parent"`
   and `as from` as structure IDs.
   Check host and guest delivery and switching between chat and tool.
   Check the other measurement forms and exported pins against build 18.
2. Verify labels, warnings, red errors, preview tags, unavailable grids
   and chat reports. Check the longer words with White font metrics
   at 1920 × 1080 and 3440 × 1440 at 100% scale. Preserve both button
   columns, readable shortcuts, panel alignment and the amber timer.
3. Run focused tests and a deliberate regression in scratch. Run the
   [full suite and evidence checks](2026-12-15-phase-11-handoff.md#evidence-and-player-testing)
   with updated Torch help and measurement expectations. Obtain a fresh
   independent result review. Check the new command, named frame, HUD
   and error recovery in the local stock client. Record outstanding
   cases. Follow the [working agreement](2026-12-15-phase-11-handoff.md#working-agreement)
   for approval and separate commits. Keep publication separate.
