# Phase 11 Task 16 — Stock-client acceptance and closeout

**Carried out. Hendrik closed Phase 11 on 22 December 2026.** The results
are in the [handoff](2026-12-15-phase-11-handoff.md#task-16-results) and the
[closing notes](../Scrapyard-Implementation-Notes.md#phase-11-closing). The
[two-player checks](#two-player-checks) below stay open.

**The plan of 21 December 2026.** Start from `6d4ddd2` on
`master`, with the [review fixes](2026-12-21-phase-11-review-fixes.md)
in `3921e89`. Follow [Task 16](2026-12-14-phase-11-authoring-and-settings.md#task-16--stock-client-acceptance-and-closeout)
and the [working agreement](2026-12-15-phase-11-handoff.md#working-agreement).
Obtain Hendrik’s approval and commit this plan before starting.

Hendrik chose one account. Run a creative offline session and a stock
client on the disposable dedicated server, including a real non-admin
rejoin. Track [two-player checks](#two-player-checks) separately. A solo
pass leaves those questions open. Task 15 stays [optional after
release](2026-12-09-roadmap.md#optional-prefab-processing-preview).
No feature, tuning, tool subtype change or public release is planned.

## What to repeat

| Earlier evidence | What Task 16 must establish |
| --- | --- |
| [Task 10 offline](../Scrapyard-Implementation-Notes.md#task-10-offline-checkpoint) and [dedicated](../Scrapyard-Implementation-Notes.md#task-10-dedicated-checkpoint) | Reuse the sites and expected results. Repeat the pin replay with the meter and the settings and permission checks with current code. The old mixed scene proved safe refusal, with only a possible grid hit. |
| [Task 12 dedicated](2026-12-21-phase-11-handoff-archive.md#dedicated-client-after-the-offline-pass) | Build 16 covered the meter and a non-admin rejoin. It predates Ground, Loot and the cleanup changes. Test all three together. |
| [Ground host timings](../Scrapyard-Implementation-Notes.md#host-timing-to-usable-ground-display) and [Loot retest](2026-12-21-phase-11-handoff-archive.md#task-14-offline-retest) | Retain the host measurements and Hendrik’s overall offline pass. Record actual pastes and per-action observations on this build. |
| [Review fix evidence](../Scrapyard-Implementation-Notes.md#review-fix-evidence) | Both schemas, 5,015 unit tests and 40 first-start plus six reload cases passed. Repeat the full suite on the final candidate. Simulated races do not prove a real clipboard write. |

## Preparation and evidence

1. Opus creates separate local, timing, player, suite and review folders
   under `..\SY-Phase11-Work\Task16`. Keep the checkout, personal saves,
   reference add-ons and old evidence untouched. Record commit, runtime
   and content manifests, effective settings, saves, actual client, server
   and Torch versions, role, input bindings, display and HUD settings.
   Keep Steam IDs, passwords and private logs out of the repository.
   Freeze one SHA-256 manifest from `6d4ddd2` for core, example and
   test sources. Match the offline install, staged and downloaded
   packages and final suite to their respective files. Record every
   diagnostic or fixture difference separately. A runtime fix starts
   a new candidate and requires fresh hashes and affected retests.
2. Start from fresh EarthEasyStation copies. Keep clean, invalid-settings
   and edited-content runs separate. Disable autosave for local replay.
   Preserve originals, hashes and restoration steps before any change.
   Confirm blank storage for defaults and record the actual save path to
   `<session name>\Storage\<script assembly>\ScrapyardSettings.xml`.
   Use distinct session names. Keep the XML backup separately because
   [Save As](../Scrapyard-Implementation-Notes.md#phase-11-task-3-world-storage)
   and world backups omit it. For the clean report check, verify
   `TrashRemovalEnabled`, `StationVoxelSupport`, `ResetOwnership` and
   `EnableSelectivePhysicsUpdates` are false. Confirm no Scrapyard
   errors or warnings in the content, settings and startup logs.
   A warning alone produces a report even without a join notice.
3. Opus prepares short player instructions in scratch for each session.
   Hendrik operates the stock client and pastes into a plain text editor.
   Use unique clipboard text before each copy test, after copying any
   commands. Save the actual paste after success or refusal, including
   after late replies. Correlate observations with times, log lines,
   screenshots and XML diffs. For read-only comparisons use a separate
   save, run `/sy director off` and wait for queued work and settling.
   Archive explicit before and after saves. Compare grid and block
   identities, ownership and item quantities, isolating normal simulation
   changes. Keep these saves separate from the unsaved replay.
4. Record expected and observed results by build and role. Distinguish
   stock observations, instrumented measurements, automation and source
   inspection. Mark each check passed, failed or unverified with a reason
   and evidence path. Preserve the first failure and a minimal replay.
   Stop affected runs on mismatched files or unsafe state. Restore on
   failure as well as success. Review any needed fix separately and
   repeat affected checks on the corrected candidate.
5. Restore bindings, resolution, UI scale and HUD state. After each
   trace restore the original debug value and source. If inherited,
   use `/sy settings reset Logging.Debug`. Compare the restored XML
   with the pre-trace copy before making other edits.

## Offline creative walkthrough

### Measure, switch tools and replay one pin

Use a fresh core and clean copy of the [example](../../mods/ScrapyardExample/Scrapyard/Structures.xml).
Check the Task 10 sites are clear first. Use the first command in the
original world, the second after changing the disposable slot and the
third for embedded groups.

```text
/sy structure "(NPC-SY) Hangar #01" seed 110 at 53700 -26450 11925
/sy structure "(NPC-SY) Hangar #01" seed 110 at 53420 -27000 11925
/sy structure "(NPC-SY) Rail Bridge 1A" seed 110 at 53490 -26725 12230
```

1. Archive the original hangar slot, offset `(-4, 3, 5)` m, pivot,
   reference axes and settled truck pose. Run `/sy tool`, check duplicate
   refusal, equip via G and use **Measure → Select Parent Grid** on
   Hangar A. Click the truck body. Expect **Fixed** on the floor.
   Paste and keep the first complete `<Pinned>`.
2. Use Reload to reach Loot and right-click to **Overlaps**. Put the
   meter away and re-equip. Expect Loot / Overlaps. Try the Ground
   controls, then return to Measure. Verify the same parent and
   placement choice. Measure the floor wheelbarrow without chat.
   Repeat switching with Reload rebound, including a non-default
   Measure choice. Restore the binding and Auto.
3. Move and rotate only the truck on the clear floor. Record any new
   grid identity, wheel roll and settling. Leave the hangar selected.
   Click the truck again without chat. Save this second truck pin and
   its measured pose. Require a changed offset and heading. Exit
   without saving. A manual Fixed retry cannot establish Auto.
4. With approval for the disposable edit, Opus replaces exactly the
   direct truck slot’s complete `<Pinned>` in Hangar #01 with that paste.
   Leave both wheelbarrow slots intact. Verify the one-element diff,
   schema and normal content load. Reload, verify selection cleanup
   and spawn Hangar B. Archive the loaded slot and the new measurement.
5. Compare the loaded planner’s pre-physics child pose in the parent
   frame with the second measurement, including the hangar pivot.
   Capture planner output in a separate replay if the stock log lacks
   precision. Check XML round-trip error within 0.001 m per offset axis
   and 0.00001 in vector length of each Forward and Up difference.
   Record spawn and settled offsets, heading, clearance and drift
   separately. Compare against the [tilted hangar evidence](../Scrapyard-Implementation-Notes.md#hangar-b-clearance-on-tilted-builds).
   Investigate unexplained placement errors before accepting replay.

### Support, reference and display checks

- Reuse the truck as parent and measure the wheelbarrow in its bed
  (Auto Fixed). Try a dynamic child on bare terrain (Auto Ground).
  Measure the static hangar as child (Ground required, Fixed refused).
  Straddle a deck edge with a mobile build. Record **both** grid and
  terrain contacts via `/sy measure`. Expect Auto refusal, unchanged
  clipboard and retained parent. Retry Fixed and Ground against that same
  parent. Paste each valid result and check full pose versus horizontal
  offset and yaw. Record inconclusive contacts separately.
- Measure an embedded Hopper Wagon against Rail Bridge and reverse the
  roles. Check both HUD rows, owner advice, **Measure only** and an
  unchanged clipboard, including a wheel hit. Verify a separately spawned
  truck against the hangar still exports. Compare tool and chat on an
  unchanged pair. Try `/sy measure parent`, a one-shot placement,
  expiry at 1,200 ticks, clear, cancel and selection of a new parent.
- On an [original build](../Content-XML.md#measure-an-original-build)
  check the name suggestion alone, then explicitly select
  `/sy measure parent as "ScrapyardExample/(NPC-SY) Hangar #01"`.
  Verify the 1.25 m pivot change. On an original with removable
  helpers, check orientation before virtual removal, bounds after
  removal and untouched live helpers. Record
  camera, cockpit and obstructed picks including grid, cell where
  required, reference, reason and paste. Restore debug after tracing.
- Check normal, light and hidden HUD, third person, bright terrain,
  loading, spawn, measurement and alerts. Compare 1920 × 1080 and
  3440 × 1440 at 100% where available. Record legibility at 200 m
  separately from loss of replication. Check anchored details when
  holstered, the strip on equip, chat focus, held inputs, Alt-Tab,
  grid paste and cancellation in all modes. Require neutral controls
  before resuming and no unintended action, clipboard write or damage.

### Ground and Loot

- Start [Ground](../Content-XML.md#preview-a-groundoffset) tool-only on
  the tracked silo at −1.5 m. Try single and rapid notches (0.25 m),
  Shift fine steps (0.01 m), both Shift clicks, Copy, clear and cancel.
  Verify the pasted attribute against the displayed draft. Cross over
  between a typed trial and handheld Copy, then a handheld draft and
  `/sy ground copy`. Expect the exact attribute and **Sent to clipboard.
  Paste to verify.** in private chat.
- From standing height compare a rover on terrain and on a raised deck
  in daylight. Distinguish planner dots, wheel ticks, gap and actual
  support. Move the target while hidden. A stale trial must refresh
  for review before copy. Record repeated parked-rover invalidation
  under the [accepted limitation](2026-12-09-roadmap.md#parked-rover-selection-in-ground).
  Keep any untested physical slope replay explicit.
- In [Loot](../Content-XML.md#check-loot-rules) Inspect, check armour
  preserves the clipboard. Verify the large-grid small cargo selector
  `CargoContainer / LargeBlockSmallContainer` and type-only
  `OxygenGenerator` with the wildcard warning outside the pasted XML.
  Check the warning after returning from the editor.
- Compare Preview and Overlaps on an untracked paste. Use
  `ScrapyardExample/BasicLoot` (large and small grid cargo rules 1
  and 2 respectively) and the separate `LootTrial/Overlap` fixture
  (rules 1 and 4). Verify totals, aim, pluses, diamonds and omitted
  counts where applicable. First notch reselects, further notches
  change the set, click scans. A tracked piece keeps its effective
  rules. Try a conflicting typed set. Check invalidation after edits,
  visible results in spectator, expiry after 3,600 continuously hidden
  updates and `/sy loot clear` preserving the other tools’ state.

## Pick and display timings

Use a separate instrumented offline host with the same game binaries,
settings and candidate sources. After a manual pick, replay the input
through the normal pick path for timed samples. Separate host server
work from drawing. This measures no network latency. Archive the
measurement diff, fixture generator, raw samples and calculation.
Verify matching manual picks with instrumentation removed. Keep probes
out of the acceptance package.

- Compare a station with at least 1,000 terminal blocks, filled cargo
  and populated programmable blocks to an armour copy with comparable
  block count and extent. Record counts, inventory load, script sizes,
  hit cell, role, simulation speed and queue depth. Keep both within
  pick limits. Warm both scenes, alternate builds and collect at least
  30 successful Measure and Ground picks per scene and action. Report
  refusals, timeouts and outliers too.
- Time server work per pick and worst update, separating snapshot and
  terminal builder reads from scheduling, delivery and client drawing.
  Measure frame intervals and overlay cost with each view active and
  hidden. Record network wait only where observable. Loot skips those
  builder reads. Report median, p95 and worst milliseconds and updates.
  Record timings without a new pass threshold. If a frame gap coincides
  with a pick, repeat the warmed series and compare with idle frames.
  Investigate gaps that recur at the same stage in both series.
- Compare with the [host trials](../Scrapyard-Implementation-Notes.md#host-timing-to-usable-ground-display).
  C uses the local fit and should adjust in the same update on an
  unchanged target. B uses server adjustment. Record which occurred
  naturally. Forced B, injected delays and simulated clipboard results
  stay diagnostic. Keep independent guest timing in the separate list.

## Dedicated walkthrough with one account

### Package and server gate

The last Unlisted core is `Meter-16`. Stage a clean runtime-only
manifest and verify the example against the [registry](../../tools/WorkshopTestItems.json)
and [Workshop procedure](2026-12-13-phase-10-signals.md#workshop-access).
Exclude tests, probes, local fixtures, credentials, backups and caches.
Present owner, app 244850, title, Mod tag, visibility, item ID, file
count and hashes for approval **before** updating core `3856055120`.
Leave example `3856055153` and probe `3855806580` alone. Resolve any
example mismatch separately. No new items or in-game publishing.
Recheck ID and Unlisted visibility after upload. Require matching
downloads on server and client with no extra files.

Use `SY-Torch-Player` alone, without `-testplugin`. Back up configuration,
permissions, session name and storage. Start protected, verify loopback
before removing the temporary password and check binding, loaded mods
and effective role on every start. Give Hendrik `127.0.0.1:27017` and
the password requirement together. Check promotion after autosaves.
Disconnect and wait for saves before each shutdown. Restore and verify
the original configuration byte for byte even if a run is interrupted.

### Admin, settings and reports

Use Creative for settings and authoring and Survival for the retained
meter and shortcut test.

1. Join with known clipboard text and signals off. Verify registration
   by log and subsequent live delivery. Check `/sy director` and single-key
   queries preserve the clipboard. Run `/sy director off`, let active
   jobs finish and stage two sites. Enable `Signals.Enabled` with both
   live, undiscovered sites in range. Disable, visit one site and
   withdraw. Re-enable and verify only the unvisited signal returns.
   Reset from **on** to the built-in off state without rejoining.
   Verify the override disappears, delivery stops and tool previews
   survive. Check no join notice repeats. Reject `banana`
   without changing the files, active value or clipboard.
2. Persist signals on and `Director.RunIntervalTicks` at 120. Verify
   the live switch, current 60 and pending 120, then both after restart.
   While running, manually change 120 to 180 in the isolated file.
   Attempt a different chat edit. Require conflict refusal, unchanged
   runtime and clipboard. Compare main and backup hashes and write
   times with those immediately after the manual edit. Check for
   stray pending files.
3. In separate stopped copies set interval zero with signals off and
   on. Expect fallback to 60, a matching log, one admin notice per
   fresh connection, no repeat across renewals and no automatic repair
   or clipboard write on join. Reconnect and verify a fresh notice.
   Paste `/sy errors` **here**. Check the revised issue wording, key,
   input and source. These settings errors block writes. Keep live
   switch tests on writable settings. Track any unobserved notice
   behaviour across switches in the [Task 6 gaps](../Scrapyard-Implementation-Notes.md#phase-11-task-6-diagnostics-and-logging).
4. Return to a clean world. Check no join notice. With zero errors
   and warnings, `/sy errors` must reply **No errors or warnings.**
   in chat and preserve the clipboard. Paste `/sy settings` (32 fields),
   a group, `/sy diagnostics`, `/sy diag`, `/sy content` and
   `/sy show theme Farm`. Check complete large reports, anchors,
   slots and sources. Inspect a structure, pool and slot. Reject
   `/sy settings 2` and an invalid lookup without changing the clipboard.
   Verify each successful report replaces it once where observable.
   Key edits and queries must leave it untouched.
5. On clean settings check `/sy repeat` for live, ended and unknown
   IDs. Expect replay for an eligible live cluster and refusal for
   ended and unknown IDs. Compare a live placement trace with the
   original seed and site. Check the missing ID hint, `/sy clusters`
   and debug-only seed and site logging.
   Enable debug before a comparison spawn and restore the old setting.

### Tool delivery, clipboard order and access

1. Repeat the three-tool switch, fixed and ground pins, Ground
   adjustment and Copy, Loot selector and marker scans on the stock
   guest. Check HUD versus typed feedback, holster, reconnect, leaving
   replication range and returning. Ensure no stale copies, selections
   or markers survive invalidation. Try rapid Loot scrolling below
   about 0.67 server sim speed in an isolated run if attainable.
   Record throttling, any 180-update wait and recovery.
2. Try each of Measure Child, Ground Copy and Loot Inspect while
   `/sy content` is arriving. After an accepted copy, expect only the
   pin, attribute or selector on success and the original clipboard
   text on failure or cancellation. Reverse the order so the newer
   report wins. Ground Refresh and rejected clicks let the report
   finish. On observable clipboard failure check the alert and retry.
   Require evidence of overlap. If loopback is too fast, mark that
   stock check unverified.

   For a controlled comparison, in a separately hashed offline
   diagnostic copy hold the last content report packet at `SendReport`
   for 120 updates before normal delivery to `ReportClient.Receive`.
   Log input, release and clipboard calls and verify the actual paste.
   Keep this change out of Workshop and the suite. No external
   latency tool is planned.

   **Skipped.** On 22 December 2026 Hendrik decided to skip step 2 and to
   treat it as irrelevant.
3. Check whether the installed player server can demote and promote
   a connected admin through an existing server control. If supported,
   try it separately with each tool active and with pending work where
   possible. Verify role changes, cleanup, denial, no late writes and
   fresh selections after promotion. Record any unavailable control
   or missed pending window as unverified. A restart cannot prove this.
4. On a clean writable save, stage a meter in cargo and retain its
   toolbar shortcut. Disconnect, confirm the save and stop. Remove
   temporary admin rights and saved promotions. Rejoin with the same
   account and verify effective non-admin status. Try a settings edit,
   signal switch, admin reports and tool grant. Check G hides the tool.
   Retrieve the meter and try all three tools via the old shortcut.
   Require no admin action, grant, report, clipboard change, authoring
   HUD, settings change or switch. Expect one admin refusal per sender
   per server session. Reconnect without restarting and verify further
   attempts stay silent and denied. Separately rejoin the interval-zero
   fixture without admin rights and confirm no validation notice. Restore the original
   configuration and confirm shutdown. Keep live role changes separate.

## Two-player checks

**Open after Phase 11.** Hendrik kept this list separate when closing the
phase on 22 December 2026. Nothing on it has been observed with two players.
Dedicated run 6 demoted and promoted the only connected player with each tool
in hand. Demoting during a pending pick was an optional step there. Nothing
records whether it was tried, so pending work stays unverified.

Carry these forward by name with status **unverified** until observed.
Arrange a separately approved setup and package for a second player.
Keep the loopback server private.

- Observe simultaneous admin and non-admin HUD, notices, clipboard
  contents and report routing on both screens. With two authors select
  different parents, drafts and Loot sets. Verify independent replies,
  markers, cancellation and reconnection on host and guest. Transfer
  the meter directly between players and check recipient permissions.
- Demote and promote while connected, with pending work in each tool.
  Check immediate cleanup, denial, no late writes and fresh selections
  after access returns. Record independent discovery while signals
  are off, shared delivery on reactivation, respawn, live EOS and
  multi-user load separately.
- For [Ground guest acceptance](2026-12-18-phase-11-task-13-ground-contact.md#acceptance-and-evidence)
  require independently replicated grids, C and B, hidden motion,
  reconnect, private results and real pastes. Repeat 30 trials per
  action, mode and idle or queued condition for Inspect, adjustment
  and Copy through usable display. Record calls, bytes, frame gaps,
  median, p95 and worst ticks and milliseconds. Verify same-update C
  adjustment and investigate stalls. Loopback cannot close this item.

Track controller cycling and the circular block menu as hardware gaps.
Keep size-limit datapad replication on the [existing loot follow-up
list](2026-12-15-phase-11-handoff.md#loot-and-processing) outside
this authoring walkthrough.

## Final suite and phase decision

1. Compare fresh unconfigured worlds against Phase 10 `8bedc7c` using
   matched template, seed, site and content. Capture effective defaults
   before overrides, director cadence, placement, signals, loot and
   persistence across reload. Compare the original 38 named cases
   and 2,915-unit baseline by behaviour. Explain intentional changes
   such as validation and wheel placement. Investigate other drift.
2. With Player stopped, isolate `SY-Torch-DevServer` configuration,
   `SYTest`, logs and storage. The runner replaces that world. Verify
   both schemas, case registrations and a fresh x64 test DLL. Freeze
   sources and run `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590`.
   Follow the [evidence rules](2026-12-15-phase-11-handoff.md#evidence-and-player-testing).
   Require a clean build, all unit and game cases, `NEXT` after save,
   cumulative `DONE` after reload and `RESULT: passed`. Archive both
   reports with run IDs and matching timestamped Keen and Torch logs.
   Classify warnings including any known Workshop HTTP 400s. Record
   the forced-stop unload gap. Verify hashes, restore storage, links
   and configuration and leave both servers stopped.
3. Give a fresh Opus reviewer the scratch snapshot and evidence for
   each result and recheck. Request a separate whole-phase review
   against Phase 10 through the final candidate, including deliberate
   regressions in scratch. Reviewers never run the game or publish.
   Resolve findings, repeat affected checks and review corrections.
4. Present Hendrik the one-account result, failures, unavailable tests
   and separate multiplayer register for the phase decision. Keep the
   [welder subtype investigation](2026-12-15-phase-11-handoff.md#before-public-release)
   open before release. No automatic waiver, phase change or release.
5. Record versions, paths, evidence, decisions and remaining work in
   the [design](../Scrapyard-Reimplementation-Design.md), [implementation
   notes](../Scrapyard-Implementation-Notes.md), [roadmap](2026-12-09-roadmap.md),
   [phase plan](2026-12-14-phase-11-authoring-and-settings.md) and
   [handoff](2026-12-15-phase-11-handoff.md). Correct the author guide
   if observations warrant it. Review the documentation independently.
   Commit code apart from documentation. Push only on request.
