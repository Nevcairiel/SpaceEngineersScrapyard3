# Phase 11: read a pick's terminal blocks directly

**22 December 2026 · Approved by Hendrik. Requested after the [pick
timings](../Scrapyard-Implementation-Notes.md#pick-timings-on-a-station-of-terminal-blocks).**
Based on `cf560c3`. Follow the
[working agreement](2026-12-15-phase-11-handoff.md#working-agreement).

## Problem

For every terminal block of the picked grids, a Measure or Ground pick asks
the game for the block's builder, a full copy of its saved state. On the
station with 1,152 terminal blocks this took most of the 4.3 to 8.4 ms by
which a pick lengthened a frame. The builder of a programmable block also
runs the `Save()` of its script. That is read in the game's code and has
not been observed.

`GridSnapshot.ReadBlock` needs two values from the builder:

- **A Remote Control's main flag.** No interface for mods has it. The
  terminal property `MainRemoteControl` returns the same field, unless
  another mod changed the control.
- **The saved name.** `CustomName` shows a generated name such as "Beacon 2"
  when none was set, and nothing else a mod can read tells the two apart.
  Only removal rules with a `Name` use it. They must not match a generated
  name, as spawning sees no name there.

`PieceMeasurer` also writes the name into `SourceBlock`. That text is shown
for prefabs only, so a live pick needs no builder for it.

Prefab analysis, spawning and Loot read no builders of live blocks and
stay as they are.

## Design

Ask for the builder only in two cases:

- The block is a Remote Control. A build has few of them, and their
  builder runs no script and holds no inventory.
- A removal rule has a `Name` equal to the block's shown name, letter for
  letter, and its `Type` and `Subtype`, where set, match the block too.

`BlockData.Name` then holds the saved name, or null if there is none. For
every other terminal block of a live pick it is null.

- **Which rules.** All `RemoveBlocks` rules with a `Name` in the loaded
  content, collected once when `SelectionWorld` is made. The definition
  that applies is known only after the read. Too many rules cost a builder
  at worst and never change a result. `ClearInventories` rules play no part
  in a live measure.
- **Without such a rule** no shown name is read.

**Worst case.** Every block that such a rule matches by its shown name
still costs a builder, and a programmable block among them runs its
`Save()`. With the example content that is a block called
`DeleteThisBlock`.

**Not chosen.** Skipping the builder when the shown name cannot be a
generated one would save a little more, but depends on how the game builds
those names. Using the shown name alone would let Measure remove a block
that spawning keeps. Reading the main flag through the terminal property
would save a few builders, but needs a fallback for a removed control that
the suite cannot test, and trusts a getter that another mod can replace.

## Change

- `Engine/Prefabs/BlockRemoval.cs`
  - `public static List<BlockSelector> Named(ContentRegistry registry)`:
    the rules above. Empty for a null registry.
  - `public static bool MatchesAny(IEnumerable<BlockSelector> rules, BlockData block)`:
    the inner loop of `For`, which then calls it.
  - Public, as the unit tests cannot reach internal members.
- `Game/Authoring/SelectionWorld.cs`: the constructor gets a third,
  required parameter `ContentRegistry content` and keeps
  `Named(content)`. Required, so that no caller leaves it out unnoticed.
  `ScrapyardSession.StartSelection` passes `Content`. The Ground client's
  world never takes a snapshot and passes null.
- `Game/Authoring/GridSnapshot.cs`: `Snapshot` and `ReadBlock` become
  instance methods. `ReadBlock` follows the design. An internal `Builders`
  counts the builders read, for the tests.
- `Engine/Prefabs/PrefabData.cs`: the comment of `BlockData.Name` says when
  a live block has one.
- The test mod's `SelectionWorld` calls and the one in
  `tests/probes/ScrapyardGroundProbe/Source/Fixtures.cs`. A world whose
  `SelectionService` gets content passes the same content, or the service
  would exclude nothing by name. That holds for the ones with a service in
  `LiveSelectionTest`, and for `FarmSupportTest`, `LootWorldTest`,
  `MeasureDelivery` and `TrackingTest.Bridge`.

## Task 1: the reads

Write the tests first and see them fail. The scripts named below are in
`..\SY-Phase11-Work`.

- **Unit, `BlockRemovalTests`.** `Named` returns the named removal rules of
  every rule set, but no rule without a name and no `ClearInventories`
  rule, and is empty for null. `MatchesAny` is false for no rules, true if
  only the last one matches, and needs name, type and subtype to agree.
- **In game, `LiveSelectionTest.CheckTerminalReads`,** on the 144 landing
  gears named "Read me", each with its own small registry. Check the names
  and the number of builders per pick:
  - No rule for that name: every `Name` is null, 0 builders.
  - A rule for "Read me": 144 names, 144 builders.
  - The same rule for the type `CargoContainer`, then for another subtype:
    every `Name` is null, 0 builders.
  - A rule for "read me": every `Name` is null, 0 builders.
- **In game, a new large static grid** with armour, two unnamed containers
  of the same subtype and two unnamed Remote Controls of the same subtype,
  the first of them set as main.
  - **Names.** The game numbers blocks of a kind, so the containers show
    different names. Require that, then set the second one's `CustomName`
    to the name that the first one shows and require that both are equal.
    Setting a name that a block already shows would do nothing. With a rule
    for that name the first container has a null `Name` and the second has
    it. The pick reads 4 builders, and 2 without such a rule.
  - **Main flag.** `Main` is true for the first Remote Control only. Set
    the flag of the first to false, then that of the second to true, in
    this order, because the game does not clear the old one. Use the
    terminal property, which the game offers for this. Pick again:
    `Main` follows.
- **In game, unchanged:** the `trimmed` check. It removes a block named
  `DeleteThisBlock` through the Wheelbarrow's rules, so it needs the
  content passed to `SelectionWorld`.

Break these on purpose, one at a time, and see a test fail:

- With `ProjectReviewFixes\mutate.py`, which runs the unit tests: the name
  filter in `Named`, and the name, type and subtype in the match.
- In the game, in a scratch clone: the saved name replaced by the shown
  one, the builder read for every terminal block, and the main flag
  inverted.

The normal build does not compile the Ground probe. After the commit,
stage it once with its `stage.py` and build it as its README says. If a
text anchor of `stage.py` no longer applies, say so in the result and leave
the script alone, as the probe's trials are finished.

Build with 0 warnings. Run all unit tests, commit, then run the full suite
with `ProjectReviewFixes\fullsuite.sh` on that commit. It must end without
a failed case or a Scrapyard error in the log.

A fresh Opus reviewer checks the result with the run output, the result
file with its run id and the log excerpts.

## Task 2: a new candidate

- **Timing copy.** Point `Make.py` in `..\SY-Phase11-Work\Task16\Timing` at
  the new commit. Its replacements in `GridSnapshot.cs` need the new method
  signatures, and the builder read goes through `PickClock.Build`. What it
  measures, the fixture and the worlds stay the same. Archive the first
  series before it is replaced.
- **Install** the new core in `SY11ReviewCore` and `SY11PickPlainCore`, and
  the timing copy of it in `SY11PickCore`, after comparing the installed
  files with the ones recorded. Keep a copy of the cores before and record
  new hashes. Use a small script like `CopiedFacing\Update.py`, since
  `Stage.py` only does a first install and names `cd8a9e5`. **SY11 Pin
  Precision Local** keeps `a7580c2`.

### Player checks

1. **SY11 Pick Timing Local.** The same run as before. It also stands in for
   the second series the [acceptance
   plan](2026-12-21-phase-11-task-16-acceptance.md#pick-and-display-timings)
   asks for, on the changed code, so it can only confirm gaps at stages that
   remain. Expected: 30 picks per scene and action, no refusal, and no
   builder read on either station, in the count as well as in the time.
   Report the frame intervals as they are, without a pass threshold. If
   picks on the terminal station still lengthen a frame clearly more than on
   armour, find out at which stage.
2. **SY11 Pick Check Local.** The same picks as before. Grids, references
   and both Ground results must equal the first run.
3. **SY11 Project Review Local.** Take a small build of your own with at
   least two blocks, not one spawned by Scrapyard. The Wheelbarrow's rules
   also remove Remote Controls, so use a build without one. Name one of its
   terminal blocks `DeleteThisBlock`, aim at the build and run `/sy measure
   parent as "ScrapyardExample/(NPC-SY) Wheelbarrow"`. The chat says
   "Support uses the original build, including excluded blocks." Rename the
   block and repeat: it says "Live placement uses the named structure's
   rules." Both times it also says "Parent: Cannot verify saved frame. Check
   a tracked copy.", which is expected. This checks the rules in the real
   session, which the suite does not. Then continue with the [open
   checks](2026-12-15-phase-11-handoff.md#3-display-input-ground-and-loot)
   on this core.

The other Measure results from `a7580c2` and `cd8a9e5` stand, since the
measure gets the same names and flags wherever it uses them.

## Documents

Commit apart from the code. Update the notes where they describe the
builder read ("Read the stored terminal name from its builder") and the
pick timings, and the order and the open decision in the handoff. Close
the decision there. Content authors see no difference, so
`Content-XML.md` stays.
