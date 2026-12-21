# Phase 11, Task 14 — Loot rule authoring

**20 December 2026 · Approved by Hendrik in `f3b4a59`.** The
[Step 4 amendment](2026-12-21-phase-11-task-14-loot-controls.md)
landed in `16a1a17`. The final code landed in `e5a156a` and Hendrik
confirmed the offline retest passed. See the [implementation and evidence](../Scrapyard-Implementation-Notes.md#phase-11-task-14--loot-rule-authoring)
for the results of [Task 14](2026-12-14-phase-11-authoring-and-settings.md#task-14--loot-rule-authoring).
Follow the [working agreement](2026-12-15-phase-11-handoff.md#working-agreement).
Leave the [parked rover investigation](2026-12-09-roadmap.md#parked-rover-selection-in-ground)
for after release. The [processing preview](2026-12-09-roadmap.md#optional-prefab-processing-preview)
is also optional after release.

## What the author sees

Equip the meter. Reload cycles Measure → Loot → Ground → Measure.
Right-click in Loot cycles Inspect → Preview → Overlaps → Inspect.
Left-click acts once on the current aim. Remember the tool and Loot
mode through switching and re-equipping. Switching never executes an
action. Preserve the Measure parent, placement and Ground draft.

| Mode or command | Result |
| --- | --- |
| Inspect · `/sy loot inspect` | Copy one selector for the exact aimed inventory block. No rule set needed. |
| Preview · `/sy loot preview [<rules>]` | Count all inventory candidates. Show matches by rule and markers for zero, one or several matches within the display limits. |
| Overlaps · `/sy loot overlaps [<rules>]` | Show only blocks matched by at least two distinct rules. Keep the same totals and explain how many blocks the filter hides. |
| `/sy loot clear` | Cancel pending Loot work, forget the preview and release its watches. Leave the clipboard and other tools’ selections alone. |

For a large-grid small cargo container, Inspect copies exactly

```xml
<Block Type="CargoContainer" Subtype="LargeBlockSmallContainer" />
```

**Hendrik’s decision, 20 December.** When the game reports an empty
subtype, copy the type-only selector. Show **Matches every subtype of
this type** with the result. Under the 21 December amendment handheld
Inspect keeps the warning and definition on the HUD until another
Loot action, mode change or exit. Typed Inspect uses private chat.
Keep the warning outside XML. Never turn a missing read, an invalid value or a long
subtype into a wildcard. Only Inspect can request a clipboard write.
Reject invalid requests before touching the clipboard. The installed
`MyClipboardHelper.SetClipboard` returns void. After it returns, say
**Sent to clipboard. Paste to verify.** Report a detectable failure
and offer a fresh Inspect to retry. Keep the wildcard warning visible
in either case.

For a paste, aim at a block and run
`/sy loot preview ScrapyardExample/BasicLoot`. Show the resolved
key and **Hypothetical · aimed group only · unprocessed · assumed
unclaimed**. Prefab processing can remove blocks and other mechanical
groups can add candidates. Both can change the pool for `Count` or
`Fraction`. In Preview or Overlaps, scroll to choose **Loot rules**
and click after the final choice appears. After a valid paste scan,
one notch explicitly reselects its key for any paste. Further notches
change the set. A new choice wins even on the same paste. A click
alone can reuse a key only on the same live group and connection.
Keep a new wheel choice through expiry of an older scan. Clear
cancels both. Typed paste scans always require a name. Tracked pieces
use their effective set and reject conflicting typed keys.

Changing between Preview and Overlaps immediately filters the existing
snapshot. A new left-click or typed preview requests a fresh snapshot.
Show the aimed block’s definition, matching rule numbers and container
names, including an explicit no-match result. A block can match several
rules. An earlier rule may skip it, leaving it available to a later
one. Eligibility never guarantees a fill. A preview shows the blocks
present at inspection time. **Cluster loot pending at scan** means the
cluster still had queued work when the server published the snapshot.
It says nothing about whether this particular block received loot.

## 1. Share eligibility and produce a selector

- Extract the pure predicate from `Engine/Loot/LootRoll.Matches`.
  Preserve `BlockRemoval.TypeName`, ordinal comparisons, the null
  subtype wildcard and short-circuiting within a rule. The roll keeps
  its original order, exclusions for already picked blocks and random
  calls. Preview evaluates every rule independently against the same
  initial candidates. Count a block once per rule even if several of
  its selectors match. Use original `LootRule.Number` and loaded order,
  including gaps after validation. Group counts by rule, even where
  two rules use the same container. Count overlap once per block.
- Use the loaded, validated registry. Preview must never call the roll,
  fill, datapad, processing or queue update paths. Do not query items,
  amounts or player deposits. Expose a narrow read-only block source.
  Never write content or change the XML schema or example mods.
- Build the fragment from the same raw definition values as
  `GameLootWorld.Blocks`. Strip one builder prefix. Preserve case and
  escape XML attributes including quotes, ampersands and whitespace
  that XML normalizes. Validate the selector through the same rules as
  `DefinitionBuilder.Sets` and `BlockXml`. Reject invalid XML characters,
  failed round trips and values that cannot fit. Never use a HUD label
  as input. Keep any warning separate from the selector.
- Pin existing seeded outcomes, random draw counts, order, queue and
  datapad behaviour before extraction. Test exact and wildcard matches,
  case, duplicate selectors, overlapping rules, zero picks, an unmatched
  subtype and a rule removed by validation. Round-trip actual fragments
  inside a minimal valid rule through the content reader. Check that the
  empty-subtype fragment omits Subtype and deliberately matches another
  subtype. Cover non-ASCII text, malformed input and size boundaries.

**Fixture correction.** The [example BasicLoot](../../mods/ScrapyardExample/Scrapyard/Loot.xml)
has three rules and five selectors. `LargeBlockSmallContainer` matches
rule 1 and `SmallBlockSmallContainer` matches rule 2. Neither matches
both. Verify those outcomes against the loaded example. For a positive
overlap use a separate test-only copy with an extra wildcard cargo rule.
Include two matching selectors in one rule to catch false overlaps.
Keep the shipped content and the three-rule report test unchanged.

## 2. Resolve the hit and build one snapshot

**Availability.** Authenticate the host or guest and require a current
selection service for all three aimed actions. If the saved cluster
table is unreadable or selection failed to start, report **Selection
unavailable** privately and stop before casting, drawing or copying.
Never infer a paste from missing tracking services. Clear always
cancels locally, even without an aim, watch, pending reply or server.
Authenticate server cleanup against the requesting connection.

1. Give Loot a dedicated read path. Share the server ray validation,
   in-world check, cast ignoring the requesting character,
   `SelectionRay.First` and the exact `BlockAt` check in
   `GridSnapshot.cs`. Keep the hit grid, obstructions, competing-model
   bounds and unambiguous cell requirement. Release the physics hit
   list on every exit. Never substitute the reference grid, nearest
   container or a display name.

   Do not call `SelectionWorld.Pick`, its full `Snapshot`, `ReadBlock`
   or `GetObjectBuilder`. The terminal block builder can serialize
   inventory items. Keep one bounded list of slim blocks on the hit
   grid for disambiguation and reuse it for preview candidates.
   Read only identity, liveness, Min, definition ID and `HasInventory`
   for the listing. Keep slim and fat block references in Game.

   Inspect checks the live, in-scene hit grid and its bounds only.
   Preview and Overlaps additionally require live, in-scene grids
   with stable membership and the aggregate limits in step 3.
   Reject missing or closing grids. A physics hit is required, but
   other members need no enabled physics or Measure-compatible
   geometry. Preserve Measure and Ground’s existing selection rules.
2. On that grid re-read the block at its minimum cell. Pin grid ID,
   Min and full definition. For a fat block require the same nonzero
   entity ID and grid. Inspect requires a live inventory block. With
   selection available, it works on tracked and untracked grids
   regardless of ownership or rule eligibility. A definite
   non-inventory hit can select a piece for preview and stays out
   of the counts. For armour without a fat block, hold the exact
   slim block in the game adapter, check object
   identity at Min and invalidate on removal or replacement even with
   an identical definition. Never use that exception for Inspect.
   Recheck the original hit before publication.
3. Resolve tracked previews directly with `ClusterTable.Find`.
   Bypass Measure’s `LivePiece` mapping, which rejects detached parts.
   Use the piece index and structure key, the record’s anchor
   structure and optional theme.
   Resolve current definitions and call `ValueResolver.LootFor` as in
   `LootQueue.Begin`. Cover theme inheritance, stand-alone anchor
   defaults, cross-mod children and explicit empty overrides. Report
   missing definitions and no effective set separately. Never silently
   fall back to another set or infer a spawn from a grid name.
4. For a tracked preview collect that record’s grids for the selected
   piece, including separately tracked parts retained after a split.
   Keep the queue’s prefab and split ordering, membership rechecks,
   tracked claim exclusion and live `ClusterTracker.Claimed` filter.
   Report exclusions separately from unmatched blocks. Reject a
   record with `Placing` set, inconsistent membership or any group
   joined to a different piece or to untracked grids.
   Check every included grid, including other mechanical components
   of the same piece, before publication. Keep the measured parent
   and its watch independent of this work.

   Once placement ends, sample `Loot.IsPending(record.Id)` at
   publication. Send the cluster-level flag with both preview modes,
   including while the queue waits for its split window. Retain the
   warning with that snapshot. A fresh request samples it again.
   A false flag gives no proof of a fill, including when loot is
   disabled. Never run, delay or drain the queue for authoring.
5. For a wholly untracked paste, resolve an explicit loaded set with
   `ContentLookup.Key` on `LootRuleSets`. Support qualified names and
   unique short names with the existing quoting and ambiguity rules.
   Use the current blocks in just the aimed mechanical group.
   Skip processing and assume no player claims, even on an owned
   paste. Show all three assumptions in both modes. Keep the same
   inventory and selector filters. Never inspect or fill contents.
6. Share the per-block listing rules from `GameLootWorld.Blocks`
   without changing the production error path. Use one live fat block
   with `HasInventory` once, regardless of inventory count. Keep the
   queue’s order within a grid. A read failure must never masquerade
   as a complete preview with zero matches. Fail a changed or unreadable
   snapshot and discard its markers.

**Installed API check.** The installed `VRage.Game` interfaces expose
`IMySlimBlock.Min`, `FatBlock`, `BlockDefinition` and grid cell lookup.
`MyEntity.HasInventory` checks whether the inventory count is positive.
The installed `Sandbox.Game` implementation of `IMyCubeGrid.GetBlocks`
visits every block even when the filter stops adding entries. A list
cap alone cannot bound the cost of this call. The concrete
`MyCubeGrid.BlocksCount` reads the count of the same block collection.
The grid interface exposes block addition, removal and ownership
events. See the local decompiles in `../SY-Phase11-Work/Task14/Planning/`.
Verify the whitelist, callback timing and stock behaviour before
depending on these calls.

## 3. Bound the work and deliver it privately

- Keep one pending Loot action and one preview per connection.
  Reuse the shared authoring pick throttle, including the direct host.
  Define the proposed budgets in one place. Start with the existing
  64-grid, 8,192-block and 1,000,000-cell selection limits across the
  whole target. Preflight the block count before enumeration, including
  inside the picker. Reject an unavailable bound. Measure unavoidable
  single-call costs for group discovery and large rejected targets.
  Preserve the existing pickers’ behaviour outside Loot.
- Receive callbacks validate bounded packets and enqueue work. Neither
  a callback nor a direct request runs a scan. Start at most one Loot
  collection **or** full verification per server update across all
  authors. Allow up to 8,192 enumerated blocks in that shared pass.
  Reuse one listing for hit and candidate data. Bound the picker’s
  separate competing-model check to one pass over the picked grid’s
  list. Charge additional components against the same budget. If
  verification needs another pass, yield under watches. Reserve
  64 retained grid checks per update across authors, round-robin.
  Callbacks only flag changes. Lost results cannot publish or draw.
  Cap live snapshots at eight server-wide with one per author. Reject
  explicitly when full. No per-tick full grid rescans for display.
- Avoid rescanning every selector for every copy of a common block.
  Share match results by exact definition within a job. Bound stored
  rule matches and candidate work. Start with 256 rules, 4,096 selectors
  per set, 65,536 selector comparisons per job and 4,096 comparisons
  per update shared across authors. Charge even failed comparisons.
  Limit concurrent jobs to eight, round-robin, with a 300-update
  deadline for all jobs. Only previews use the rule and selector
  limits. Check the rule count first, then sum selector counts with
  an early stop at the cap plus one before matching. Refuse an
  oversized set with its key, exceeded limit and maximum. Keep the
  set loaded and available to gameplay. Include collection,
  final verification and cancellation in timings. Compare against
  the current build under load before accepting the numbers.
- Acquire independent watches before yielding. On a change of access,
  connection, membership, claim eligibility, block identity or
  definition, discard stale work. Detect added and removed blocks
  as well as replacements at the same Min. Verify candidates before
  publication. Never retain a live inventory reference. Release all
  watches on every failure, cancellation, replacement and teardown.
- Watch all tracked grids of the piece, including excluded ones.
  On `OnBlockOwnershipChanged`, mark the grid for a claim recheck.
  Before publication and during budgeted retained checks compare
  the tracked flag and live `ClusterTracker.Claimed` with the original
  eligibility. Invalidate if eligibility changes or the read fails.
  An NPC-to-NPC transfer with unchanged eligibility keeps the preview.
  Ownership changes alone do not affect hypothetical pastes. Never
  subscribe to inventory item changes.
- Use one versioned Loot packet family through the existing private
  report dispatch. Keep each message within `ReportWire.MaxPacket`
  (4,096 bytes). Hosts take the direct path with identical validation
  and display bounds. Guests send an action, a ray for aimed requests
  and an optional rules key for previews. Clear carries neither.
  Never accept candidate IDs, claims, matches or XML from them.
  Check direction, sender, current admin, player, peer, session key,
  monotonic request number and unique ticket. Reject invalid fields,
  nonfinite coordinates, bad UTF-8, duplicate records, inconsistent
  totals, extra bytes and old or wrong-action replies.
- Keep the resolved key, complete totals, aimed result, paste scope
  and pending flag mandatory for the applicable previews. Only
  Inspect replies carry selector data. Rebuild XML from validated
  type and subtype at the client. A preview sends
  compact per-rule counts and marker identities with their match
  counts. Fit counts and markers deterministically by actual encoded
  size. Show how many rules and markers were omitted. If mandatory
  details cannot fit, report a size error. Never truncate a selector,
  silently remove a warning or present partial counts as complete.
  Inspect replies must include authoritative grid ID, Min, fat block
  ID and the raw type and subtype. Re-read that exact inventory block
  locally on host and guest. Refuse missing replication, a moved or
  replaced block or any mismatch before writing. Derive wildcard
  status from the validated subtype.
- Arbitrate clipboard ownership with Measure, Ground and report copies
  through `CommandChat` and the handheld paths. A newer copy intent
  cancels the old one even before a sampled click runs. Reject late,
  repeated, mismatched and unsolicited replies. Recheck access, intent,
  target identity and tool focus where required immediately before a
  single write. A pending handheld Inspect loses permission on mode
  change, unequip or focus loss. Typed Inspect works without the item.
  Preview, Overlaps, Clear and rejected requests never call the helper.
  Verify this with a spy and sentinel text. Exercise the throwing helper,
  retry and actual paste on the stock client for both exact and type-only
  selectors. Aim at the stock large-grid O₂/H₂ generator. Its
  `OxygenGenerator` definition has an empty subtype in
  `CubeBlocks_Production.sbc`. Expect exactly
  `<Block Type="OxygenGenerator" />` and a separate wildcard warning.
  Load that pasted selector with the content reader and verify it
  matches the small-grid `OxygenGeneratorSmall` subtype too.

## 4. Integrate the meter, chat and HUD

1. Replace the two-tool switch and numeric Ground assumptions with
   explicit tool identities and a cycle of available tools. Audit
   `ToolControls`, both existing clients, `ToolStrip`, `ToolHud`, input,
   session drawing and typed selection. Preserve Reload remapping,
   the shared native paste guard, Ground wheel/reset behaviour and
   Measure placement. Ignore held or conflicting presses. Suppress
   actions while typing, rebinding or waiting for the current result.
2. Add the four forms to the command catalogue, parser, generated
   help and routing. Test quoted keys, ambiguous and unknown names,
   surplus arguments, missing actions and wrong-case keys. Never fall
   through to a generic copy or spawn command. A typed preview can
   display without the item. On success select Loot and its requested
   mode unless a newer choice superseded it.
3. Draw private markers against the correct grid-local block positions.
   Use different shapes and colours for zero, one and several matches.
   Prioritize the aimed inventory block and overlaps, then use stable
   grid and cell order. Allow up to 48 markers and eight rule rows.
   Show counts even when no markers survive
   the filter. Distinguish no overlaps, no inventory, no set, exclusions
   and unavailable replication. Keep paste scope and queue warnings
   visible even at the row cap. Keep the same retained markers across
   filters. Filtering does not rescan. Drawing the result resets its
   3,600-update hidden timer. The 1,200-update timeout guards server
   contact. Keep full match counts independent of the display cap.
4. Bind and verify identities locally before drawing. Follow rigid grid
   motion. Hide stale markers immediately on missing replication,
   block changes, access loss or a lost watch. Invalidate on the
   server for changed membership, claim eligibility, block identity,
   inventory capability or definition. Deposits and withdrawals
   leave the preview intact.
   Correlate invalidations with the snapshot and expire locally even
   if a notification is lost. Hide other tools’ overlays, keep the
   chosen mode on re-equip and never revive expired results. Clear
   previews on disconnect, demotion, reset and unload.

## Acceptance and evidence

The table records the planned coverage. See the [final run](2026-12-21-phase-11-handoff-archive.md#task-14-evidence)
and [offline retest](2026-12-21-phase-11-handoff-archive.md#task-14-offline-retest)
for recorded results. The overall player pass does not establish each
individual case. Independent guest checks remain for phase closeout.

| Check | Required evidence |
| --- | --- |
| Reader and roll | Compare the existing roll and a test oracle for identical inputs, ordered candidates, fixed seeds and scripted draws. Demonstrate that a later rule can pick a skipped block. Check selector round trips and wildcard warnings with a real reader. |
| Picking | Use a multi-block subgrid, a multi-cell cargo block hit away from its Min, an ambiguous hit, a neighbouring projecting wheel, an obstruction, armour, an unfinished block and a block with two inventories. Check that unrelated Measure-incompatible blocks or a subgrid with disabled physics do not veto a valid hit. Refuse ambiguous copies. Replace slim-only armour and a guest’s inventory block at the same cell. Clear after loss without aiming. |
| Scope | Exercise owned pastes, tracked defaults and overrides, missing keys, mixed tracking, detached parts, claimed grids, changed owners, replacement at the same cell and two pieces sharing a structure. Compare candidates with the live listing on an equivalent test fixture. |
| Availability | With an unreadable saved table or failed selection startup, verify private refusal before a pick on host and guest, unchanged clipboard and working Clear. With selection restored, Inspect an owned paste without a rule set. |
| Preview state | Verify both filters on an owned paste with removable blocks and a separate group. Check the scope label. Reject placement in progress. Test the split wait, partial queue progress, completion and disabled loot. Verify the pending label changes only on a fresh scan. |
| Claims | Keep a preview across an NPC-to-NPC transfer and a redundant ownership event. Invalidate on claim or release, including a formerly excluded grid. Repeat during queued work. |
| Read boundary | Verify by adapter tests and a call-path check that Loot creates no block or inventory object builders, reads no items and subscribes to no item events. Include populated cargo and a loaded projector in the group. |
| No side effects | Compare inventory contents, deposits, grid membership, pending loot progress, subsequent draws, fills and datapads with and without preview. Exercise event re-entry, disabled loot and work pending across a preview. Use isolated fixtures and unchanged example content. |
| Preview limits | Load otherwise valid sets with 257 rules or 4,097 selectors separately. Assert named refusals in both modes, successful Inspect, unchanged loaded content and unchanged normal rolls. |
| Delivery | Compare direct host and loopback guest. Exercise competing authors, malformed or delayed replies, report races, connection reuse, live access loss, cancellation, expiry, failure during reads and shutdown. Assert private replies, bounded work and zero leaked watches. |
| Handheld | Go from a selected Measure parent to Loot / Overlaps, holster and re-equip, then return to the same parent and Ground draft. Test remapped and unassigned Reload, paste dismissal, typing, lost focus, camera movement, bright terrain, 1920 × 1080 and 3440 × 1440. |
| Limits | Exercise just below, at and above each cap, multibyte names, dense overlaps, many identical blocks and large rejected targets. Saturate jobs and retained watches alongside Ground and normal loot. Assert global scan, verification and comparison bounds and fair progress. Measure server and draw cost, allocations, packet sizes and waiting time. |

Work in the four steps above. Start each with failing targeted tests.
Keep pure C# 6 in Engine and game calls in Game. In scratch, deliberately
broaden a subtype, count two selectors as two rules, accept a replaced
block, bypass a claim and deliver a stale Inspect reply. Each fault must
fail a targeted test. Preserve the baseline and repeat clean checks.

Run the build, schema checks and unit suite. Register game cases in
`GameTestList` and `tools/InGameCases.txt`. Use the isolated two-start
[dev suite and evidence rules](2026-12-15-phase-11-handoff.md#evidence-and-player-testing).
Have Hendrik check the meter on a disposable offline copy. Record
independent guest delivery and privacy with replicated grids at
[phase closeout](2026-12-14-phase-11-authoring-and-settings.md#task-16--stock-client-acceptance-and-closeout).
Separate simulations from player observations. Update the guide,
implementation notes, design, roadmap and handoff. Get fresh Astra
review for each result and recheck, then separate approval for code
and documentation commits. No Workshop update is included.
