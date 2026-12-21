# Phase 11 review fixes before stock-client acceptance

**21 December 2026 · Proposed for review.** Start from `7cc44a5`.
Address the two Astra clipboard findings and Fable’s command guidance
and cleanup findings in one code and test change. Follow the
[working agreement](2026-12-15-phase-11-handoff.md#working-agreement).
Obtain Hendrik’s approval and commit the reviewed plan before coding.

## 1. Give the newest copy action priority

An admin requests `/sy content` and clicks Measure Child or Ground
Copy before the report arrives. The last report packet can arrive
after input sampling but before the next simulation update. Astra
reproduced two writes in both simulated guest cases. A failed
measurement then left the old report on the clipboard.

- In `Engine/Commands/CommandChat.BindAuthoring` bind the current
  report client’s cancellation to the two handheld input paths.
  In `Engine/Authoring/ToolControls.Sample` and `GroundInput.Sample`
  cancel pending report assembly alongside the existing Loot copy
  cancellation, at the same accepted child or Copy edge. Use a
  narrow callback. Sampling must not dispatch requests, call the
  clipboard, advance the current tool’s revision or revoke its own
  copy permission. Maintain the existing controls when Loot is absent.
- Keep the dispatch checks and existing guards for later reports.
  A newer report retires the sampled click through Measure’s
  revision or Ground’s copy permit. An accepted copy intent that
  subsequently fails, loses focus or is cancelled cannot revive an
  older request. Never cancel a report for parent selection, a
  Ground Inspect, Refresh or adjustment, or a rejected input edge.
  Keep typed commands and Loot Inspect working in both orders.
- In `Engine/Reports/ReportClient.Receive` check that the captured
  request is still pending after the admin callback before collecting
  or clearing ticketed data. Exercise cancellation and replacement
  during that callback. A stale packet must neither write nor clear
  a newer report. Preserve denial and join notice behaviour.

Start with failing tests in `GroundInputTests.cs` and
`LootClipboardTests.cs` in the `GroundDeliveryTests` fixture.
Deliver a single packet and the last
part of a multipart report between sample and update. Assert zero
old writes and notifications, exactly one expected XML write on
success and an unchanged sentinel on failure. Reverse the order,
exercise Refresh in both orders and test a rejected edge. Cover
re-entry in `ReportTransferTests`. Include the direct host and
simulated guest where their delivery timing differs.

## 2. Describe what the clipboard helper can confirm

In `GroundClient` replace the typed `Copied …` message after a normal
helper return with the exact attribute and **Sent to clipboard. Paste
to verify.** Keep the value and XML formatting unchanged. Preserve
the handheld HUD, private routing, exception message and retry,
including a changed result that needs review before copying.
Extend `GroundDeliveryTests` to assert the text and write count on
success, failure and retry. Keep the existing layout checks. A helper
return alone cannot establish that the player pasted the value.

## 3. Correct the missing-cluster reply

**Hendrik’s decision, 21 December.** Keep Task 6’s debug-only logging
of spawn details. Do not change logging defaults, log destinations,
retention, save data or live repeat behaviour.

Update `Game/Commands/CommandServer.Repeat` and the exact missing-ID
assertion in `CommandsTest`. Keep the ID and `/sy clusters` hint.
Explain that repeat by ID needs a live cluster. For example, for
ID 999999 use the following private reply before the error prefix.

> No live cluster has ID 999999. See /sy clusters for live IDs.
> For an ended cluster, check the world log for the seed and site
> only if debug logging was on at spawn. Use /sy debug on for future spawns.

Do not imply that enabling debug now recovers old data or that a
rotating log still holds the record. Check the reply for a missing ID
and an ended ID, the line budget, existing live `here` and `at` cases
and unchanged refusal behaviour. Verify normal service lines with
debug off and on in `SessionLogTests`.

## 4. Finish cleanup even if a revoke throws

Share the cleanup path between `Commands.AccessLost` in
`Game/ScrapyardSession.Selection.cs` and `ReportAdmin` in
`Game/ScrapyardSession.Reports.cs`. Each can observe loss of admin
access. Both must attempt Loot, Ground and Measure revocation for
the same player in that order, including during partial startup.
Use nested `try/finally` or equivalent independent guards. Keep
exceptions observable through existing fault handling and never
grant access on failure. Keep the one-refusal rule. Repeated cleanup
for the same player must be safe.

Test the shared logic with throwing callbacks for Loot and Ground
separately and together, absent services and repeated calls. Verify
the remaining callbacks run for the right ID and another player’s
state survives. Exercise both callers, including report delivery
without a chat refusal. Keep test injection outside production game
behaviour. This is defensive hardening. No retained access was
reproduced in normal play.

## Verification and closeout

- Keep C# 6, LF and the Engine/Game boundary. In scratch reverse each
  fix independently and confirm targeted failures. Rebuild cleanly,
  verify both schemas and run the fresh x64 unit assembly. Compare
  with the [Task 14 evidence](2026-12-15-phase-11-handoff.md#task-14-evidence).
- Run the isolated two-start dev suite per the [evidence rules](2026-12-15-phase-11-handoff.md#evidence-and-player-testing).
  Extend existing cases where possible. Register any new cases in
  both lists. Preserve the frozen sources, run output, both reports,
  IDs and matching log excerpts. Check restoration and shutdown.
  Request fresh Astra review for the result and any recheck.
- After code approval and commit, update the design (§5.2 and §9),
  implementation notes, roadmap and handoff separately. Correct the
  repeat guidance for both themes and structures. Explain how to
  recreate a spawn with known inputs and where to look for retained
  `Scrapyard-A.log` or `Scrapyard-B.log` entries in world storage.
  Review the documents and obtain separate commit approval.
- Carry Fable’s performance question into [Task 16](2026-12-14-phase-11-authoring-and-settings.md#task-16--stock-client-acceptance-and-closeout).
  Time Measure and Ground picks on a station with at least 1,000
  terminals, including filled cargo and programmable blocks. Compare
  with a similar armour build. Record server costs separately from
  rendering and network time. Loot uses `LootRead` and bypasses
  `GridSnapshot.ReadBlock`. No optimization or new player package
  is part of these fixes.
