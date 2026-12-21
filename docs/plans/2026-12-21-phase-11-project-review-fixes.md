# Phase 11 fixes from the project review

**21 December 2026 · Approved by Hendrik.** Based on `62106ba`. Five
Opus 5.6 reviewers read the whole project at `e346230`. The wheel fix
from that review landed in `e496400`. The reports are in
`..\SY-Phase11-Work\FullReview-20261221\reports` (A to E). Task 16 stays
paused until these fixes land, because Tasks 3 and 4 change tools it
tests. Follow the [working agreement](2026-12-15-phase-11-handoff.md#working-agreement).

| Task | Fixes | Report |
| --- | --- | --- |
| 1 | Spawned clusters use up the game's NPC block budget | A 2.1 |
| 2 | A wreck without ownable blocks counts forever | A 2.2 |
| 3 | A measured child gets no advice about its definition's frame | C 2.1 |
| 4 | Ground hides that a paste uses default limits | D 2.1 |
| 5 | Small fixes and missing tests | B 2.1, B 2.2, D 2.4, D 3, E M4, E L1, E L2 |
| 6 | Archive the finished part of the handoff | E M5 |

Each task is one step for review, in this order. Tasks 1
and 2 change spawned clusters. The others do not depend on them.

## 1. Stop charging clusters to the NPC block budget

All NPC identities share the world setting `PiratePCU`, 25,000 by
default. `PieceHandle.TrySpawn` passes `SpawningOptions.SetAuthorship`,
so the game books every block as built by the faction's founder and
charges it to that budget. The review calculated about 2,700 PCU for an
average example cluster. After nine or ten clusters cargo ships, random
encounters, pirate drones and new planetary encounters stop. The
mechanism was read in the game's code and not yet seen in a world.

**Decision by Hendrik.** Wrecks stop counting against the budget. They
keep the NPC faction as owner.

- In `Game/Spawning/PieceHandle.TrySpawn` pass only
  `SpawningOptions.UseOnlyWorldMatrix`. With an owner id the game still
  sets `Owner` and `ShareMode = Faction` on every block.
- In `Game/Spawning/PieceBuilder.Reset` set `BuiltBy = 0` on every block
  of the copy. The shipped prefabs carry no builder, but another
  author's can. An id that matches a player in the world would charge
  the wreck to that player.
- Comment both places with the reason, so nobody restores the flag.

Start with the test. `PiecesStandTest` requires the founder of SCRAP as
`BuiltBy` of every truck block. Change it to require 0, and require the
founder as `OwnerId` of every truck block that has an owner. To cover
the reset, hold the truck's prefab with `ScrapyardSession.Prefabs.Acquire`,
as `ProcessingClearsTest` does, and set the test player's identity as
`BuiltBy` on one block that processing keeps. `ClaimTest` shows how to
find that identity. A made-up id proves nothing, because the game clears
a builder it does not know. Put the old value back and release the
prefab in the clean-up too. Run the case once with each half of the
change left out and keep both failures as evidence.

Correct the documents that say the game sets `BuiltBy`: design §6.1
step 5 ("sets `Owner` and `BuiltBy` on every block") and the spawn call in the
notes. Record there that

- a builder of 0 is not charged to anyone,
- a claimed wreck counts against no player, before or after this change,
- only the console version checks a loaded world for more than 50,000
  PCU without a builder (`TestUncountedPCUs`, `IsIgnorePcuAllowed`),
- "Remove owner" on the admin screen deletes an identity that has built
  nothing, which can now be the founder of SCRAP.

**Player check.** Turn cargo ships and encounters off, so that nothing
else moves the figure. Note "NPC PCU" on the admin screen, spawn a Works
with `/sy` and look again. The figure must not change. Claim one of its
blocks and confirm that this still works. Clusters that stand from
before the fix keep counting until they are removed.

## 2. End a cluster whose wrecks have nothing left to own

A tracked grid counts while it is ownable and unclaimed. Players can
grind every ownable block off a truck without splitting it. The hulk
stays "ownable" from its prefab, so it holds one of the area's ten
places and its signal for good, also after a reload.

- Add a transient `Owned` to `TrackedGrid`: the grid has been seen with
  an owner in this session. Do not save it.
- Add `ClusterTable.SetOwned(long entityId, bool owned)`. True notes
  `Owned`. False on a grid already noted sets `Ownable = false` and looks
  at the record. False on any other grid changes nothing. It never sets
  `Ownable` to true, because a block can have an owner without making
  the grid ownable by the measure's rule.
- In `ClusterTracker.Update` call it with `HasOwner(watched.Grid)` right
  after `SetClaimed`, inside the held ends.

Waiting until an owner was seen protects two cases. A new grid is
asked before its owners may be known. A world loaded with
`ResetOwnership` has no owners at all, and its clusters keep counting as
they do today. A hulk saved before this fix also keeps counting.

Grinding a block below its hacking line already leaves it without an
owner. A grid whose last owned block reaches that point therefore ends
its cluster before the block is gone or claimed. That is accepted.
Such an end is final, as after a claim.

Unit tests in `Tracking/ClusterTableTests.cs`:

- Owned, then not owned: the cluster of one grid ends, gives its place
  back only through the usual ended memory, and stays ended.
- Never owned: a report of no owner changes nothing.
- Two ownable grids: stripping one leaves the cluster live. Stripping or
  claiming the other ends it.
- A cluster of unownable grids only stays live.
- Owner lost while the ends are held: decided at the release.
- An unownable grid seen with an owner does not become ownable.

Add an in-game case `cluster-stripped` after `cluster-claimed`, in
`GameTestList` and `tools/InGameCases.txt`, at the truck's shared site.
Give all owned blocks of a spawned truck but one to nobody, and check
that the cluster is live. Choose the last one so that
`WillRemoveBlockSplitGrid` is false for it, then remove it with
`RemoveBlock`. Fail if the grid splits. Two updates later the cluster
must have ended with an ended entry at its centre. Clean up as
`ClaimTest` does. The suite then has 41 first-start and 6 reload cases.

Extend design §5.1 where it explains grids without ownable blocks. Its
sentence that a grid counts again once the player-owned blocks are ground
off then holds only while another ownable block is left. Add the reason
to design §5.4, which names only claimed and split grids.

## 3. Warn when a measured child has its own frame

Selecting a parent looks up its grid name among the structures. If that
definition has another pivot, facing or footprint, the author is told
to use `/sy measure parent as`. `SelectionService.Measure` picks the
child without this lookup. A plain measurement of a pasted Fence #01
gives a pin that looks right and is turned by 90° when it is spawned.

- Pass the lookup for the child too. Rename `suggestParent` to
  `suggest` along the path from `Pick` to `LivePiece.Live`. Keep the live
  geometry and the copied pin exactly as they are.
- `FrameCheck.Summary` and `Advice` and `MeasureText.Suggest` say
  "parent" in their texts. Give them the role. The child's texts say
  "Child". The parent's stay as they are.
- The child's command is `/sy measure as "<id>"` unless the author chose
  the mode (`MeasureReason.Explicit`). Then it is
  `/sy measure fixed as "<id>"` or `/sy measure ground as "<id>"`. A
  dynamic paste of a `ForceStatic` definition measures as Fixed, and
  `fixed as` would be refused. Without a mode the retry picks Ground.
  If the author chose Fixed for such a piece, the retry still answers
  "Static pieces require ground placement." That is accepted, because it
  names the solution.
- Chat shows the full command. The panel and the preview label keep
  their short form without an id: **Try /sy measure as**, **fixed as** or
  **ground as**. The panel takes the reason from `last.Reason`, the label
  from `pair.Reason`. A fixed pin ignores a difference in ground lift alone, as the
  existing `child.IgnoreGroundLift()` does. No advice for a tracked
  child, a prefab group, or a name that matches no or several
  definitions.
- The network packet already carries this check for both roles. Keep
  the format and `MeasureRole.Valid` unchanged.

Extend `LiveFrameTests` for host and guest: a child whose definition
turns and moves it gets the advice in chat, panel and label, and the
command in chat parses back to the same id. Cover automatic mode and both chosen
modes, a dynamic paste of a `ForceStatic` definition, a matching child
without advice, a lift-only difference in both modes and an id too long
to suggest. Following the advice must remove the difference, except for
the refused Fixed above. If the advice makes a reply too long,
`MeasureServer.Send` clears `Measured.Check` and packs again before it
falls back to `ReplyTooLong`. Test that the pin survives.
Assert that the copied XML is byte-equal to today's.
`KeyedOriginalPreservesOrientationAndRawContacts` asserts today that a
plain child has no `Check`. Change that expectation on purpose.

Add a sentence to *Use the SY Authoring Tool* in the author guide.

**Player check.** Paste Fence #01, measure it as a child of the Hangar
with the tool, read the advice, then follow it in chat.

## 4. Say which limits Ground uses for a paste

For an untracked build Ground uses the defaults of 25° and 3 m, the
grid's own static or dynamic state and its helper blocks. The panel
says only "Live". On a 10° slope Ground shows no problem for a building
the spawner refuses under `MaxSlope="8"`. The Task 13 plan asked for a
label, and for a flag on pieces whose other groups spawn elsewhere. The
server already sends both notices.

- In `GroundLayout.Describe` extend the existing **Frame** row. A paste
  reads **Live · default limits 25° / 3 m**, with the numbers from
  `ContentDefaults`. With `OtherGroupsRespawn` a piece reads
  **Tracked · other groups respawn**. Use the warning colour for both.
  Add no new row. The fullest panel has no space left at 1920×1080, and
  a mandatory row that does not fit hides the whole panel.
- `GroundClient.Present` explains it in chat, before the measured values
  because long messages lose their end. For a paste: default limits, this
  grid's static state, helper blocks included, check a spawned copy. For
  other groups: "Other groups respawn. Avoid duplicate slots.", the text
  Measure uses.
- Show both also when the prediction fails. Copy stays allowed.
- Remove `GroundTrial.OtherGroups`, which nothing reads.

Tests in `GroundLayoutTests.cs` and the chat tests: a paste, a tracked
piece with one group and with several, a failed prediction, and a panel
object reused from a paste for a tracked piece and back. The fullest
panel in `GroundDepthTests` must still fit at 1920×1080 and 3440×1440
with each of the two texts, and neither may be cut off.

Tell the author in *Preview a GroundOffset* to check the final value on
a spawned copy.

**Player check.** Open Ground on a paste and on a tracked piece.

## 5. Small fixes and missing tests

- **Datapad titles.** Apply the text's brace rule to `Title`: `{{`
  becomes `{`, a single brace is an error. Move the rule out of
  `DatapadText.Clean` into one method both use. Measure the limits on
  the cleaned title, or on the title as written if its braces are wrong.
  Keep the body's messages. The title's say "in the title". Update the
  schema text of `Title`, regenerate both XSD files and correct design
  §4 to name the title.
- **Example add-on.** Delete `mods/ScrapyardExampleAddOn/Data/ContainerTypes.sbc`.
  Its one type repeats the example's, and the add-on already depends on
  the example. Approving this plan approves this change to the example
  content. Check the `loot-*` cases and the example content tests.
- **Diagnostics.** In `ScrapyardSession.Diagnostics` pass the
  director's exception to `_reportsGuard`, as `RenderReport` does, and
  end the line with "Check the server log."
- **Shutdown.** Put `_lootClient?.Unload()` and `_lootServer?.Unload()`
  into a `try` of their own like their neighbours, so that a failure
  cannot leave the others running. The client reports to `_toolGuard`,
  the server to `_selectionGuard`.
- **Tests only.** Write each so that it fails on the change named:
  - Every public field of `MeasureRole` crosses `MeasureWire`. Fill the
    fields by reflection and list derived ones by name. Fails on a new
    field that is not sent.
  - Every plain field directly in `WorldSettings` can be set. Write each
    setting of the table and require that every such field was changed by
    one. Skip the three groups, which have their own tests. Names differ
    (`DirectorEnabled` is `Director.Enabled`), so do not compare them.
    Replaces the handwritten names in `WorldSettingsTests`.
  - A Loot preview refuses a piece that is still spawning with the text
    of `MeasureError.StillSpawning`. The existing case also passes on a
    later check.
  - A Loot job on the server ends after its 300 ticks.

## 6. Archive the finished part of the handoff

About 235 lines of the handoff are current. Move the finished sections,
from *Task 14 decisions and commits* to *Tested baseline*, to
`2026-12-21-phase-11-handoff-archive.md`. Change nothing in them but
their links. Keep in the handoff: *Start here*, the Task 16 checkpoint,
*Tool decisions to preserve*, *Open player checks*, *Before public
release* and everything from *Working agreement* on. Put the
current loot tool decisions from *Task 14* into *Tool decisions to
preserve*. Link the archive once from the top.

Correct links in both directions: links to a moved section in all of
`docs/`, links from the archive to kept sections, and the link from *Tool
decisions to preserve* to Step 4c. Check all links and anchors in `docs/`
with a script. Correct the design sentence that says later tasks cover
measurement and debug drawing. Documents only. Do this last, so that it
includes the results above.

## Checks and commits

- Write the failing test first in every task. For each new rule also
  break the code on purpose in a scratch copy and see a test fail.
- Run all unit tests after each task, and the full suite with
  `tools/Run-Tests.ps1 -TimeoutSeconds 590` after Tasks 1 to 5.
  Follow the [evidence rules](2026-12-15-phase-11-handoff.md#evidence-and-player-testing).
- Commit complete steps as they pass, code apart from documents. A fresh
  Opus reviewer reads each result. Report each finished task to Hendrik.
- After Task 5 build a new local test package for the player checks and
  Task 16, with its own hash list. Leave `SY11PrecisionCore` and the save
  **SY11 Pin Precision Local** as they are. No Workshop upload.

## Not in this plan

- A dropped second "busy" reply on a slow server (D 2.3), together with
  the planned check of the wheel on a slow server.
- A "busy" reply that clears the parent on a host's screen (C 2.2). It
  needs a second pick within 0.25 s and the next pick repairs it.
- The larger cleanups of the authoring code (E M1 to M3, M6, M7). They
  pay off with a fourth tool mode, and none is planned.
