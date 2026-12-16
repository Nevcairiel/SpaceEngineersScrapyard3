# Phase 11 Task 10 follow-up — Private alerts and clearer reports

**Approved plan, 2026-12-16.** Astra passed the revised plan. Start from `2a30d6a` on `master`.
This is the [queued work](2026-12-14-phase-11-authoring-and-settings.md#queued-follow-up--private-alerts-and-clearer-settings)
between the [player checkpoint](../Scrapyard-Implementation-Notes.md#task-10-milestone-review)
and Task 10a. Follow the [working agreement](2026-12-15-phase-11-handoff.md#working-agreement).
Keep the wheel investigation, batch commands and handheld tool separate.

## 1. What the player sees

A refused edit gets a short red **SY error · See chat** on the local HUD.
Private chat keeps the reason and remedy, even with the HUD hidden.
A successful edit with a caution gets an amber **SY warning · See chat**.
Example chat bodies, with the game's sender and timestamp omitted, follow.

```text
ERROR  Settings file changed. Reload the world to adopt it or restore the previous file and retry.

WARNING  Director.MaxClustersPerArea 10 -> 0 (world), saved for next world load (active 10)
Zero stops all director attempts. Use a positive limit to allow spawns.
```

These illustrate prominence. Retain the actual old and new values,
source and timing in edit replies. Ordinary successful results keep
their existing confirmation. Only an authorized, successful clipboard
call gets the existing white paste reminder.

### Decide severity where the outcome is known

| Outcome | Treatment |
| --- | --- |
| Syntax or permission refusal, unavailable command, failed save or edit conflict, failed lookup, busy, timeout, invalid reply already surfaced to the player, clipboard failure | Error. Preserve the remedy and any retained-state information. |
| No parent, missed pick, ambiguous support or any failed measurement, failed spawn or zero pieces added | Error. Keep manual retry guidance. Never claim a pin was copied. |
| A setting saved but immediate activation failed | Error. Say what was saved and what is still running or unavailable. |
| Accepted edit with a validation warning, irreversible discovery warning, pending-file cleanup issue or logging problem | Warning. Preserve the successful result and the caution. A query exposing fallback, blocked writes or an unavailable service also gets a warning. |
| Partial spawn or dropped pieces, restricted prefab group, measure-only result, lost parent, confirmed measurement with no preview data | Warning. Keep the specific limitation and existing clipboard rules. |
| Help, progress, ordinary status, an empty cluster list, clear, normal pending changes, successful selection or export | Neutral. Routine live-helper, movement, ground-orientation and sibling-position explanations stay in chat without triggering repeated alerts. |
| Startup error notice | One error through the existing admin-only join decision. Warning-only and clean joins stay silent. |
| Successful report containing diagnostics or validation errors | Neutral copy confirmation. The report's contents do not determine the command's severity. A clean `/sy errors` gives the existing neutral chat response and preserves the clipboard. |

Distinguish a missing drawing in the measurement result from a later
replication gap. Keep the existing preview-unavailable label during a
gap without firing alerts each frame. Keep intentionally silent cases
silent, including ignored packets and suppressed repeat denials.

### Deliver the feedback privately

- Introduce one small severity value in Engine and a shared local
  presentation path in Game. Classify from typed outcomes, control
  branches and validation records. Never search English prose, XML,
  names or report bodies for trigger words. Keep game calls out of Engine.
- For ordinary commands, carry severity from `CommandServer`,
  `SettingsService` and the eventual `SpawnReply` completion to packing.
  Include startup failure and local send failure. Keep the initial spawn
  progress separate from its later completion. Determine partial success
  from the same outcomes that give the displayed counts.
- Reserve the exact leading strings `ERROR  ` and `WARNING  ` (two spaces)
  as visible tags in a **ticketed command reply body**. Encode only on
  the first packet of an outcome. A neutral body or continuation that
  would start with either tag must be disambiguated before fitting
  (for example with a neutral `Info  ` prefix). Test a spawned ID that
  begins with a tag. Do not interpret embedded lines or ordinary chat.
  Recognize tags only at the start of validated replies, including the
  direct host reply. No new channel or extra severity packet.
- Keep the 16-byte ticket, newline, 2,000-byte packet and 1,983-byte
  UTF-8 body limit. Budget the tag before fitting the first row and
  optional heading. Continue on whole rows without repeating the alert.
  Only shorten an individually oversized row at a character boundary.
  Never truncate a previously packed multiline body to add a label.
  Keep the exact unticketed admin refusal and pending-request check
  intact. Apply its error label locally **after** it passes that check.
- Give `CommandChat` one acceptance method for a ticket and body.
  `Received` calls it after unpacking. For local replies pass those
  arguments directly from `ScrapyardSession.Reply` via `CommandClient`,
  mapping a null ticket to `NoTicket` instead of calling `Show(line)`
  unconditionally. Keep synchronous host delivery and valid delayed
  ticketed completions. A wrong ticket or unsolicited refusal stays
  silent. Preserve the dedicated sender-zero check.
- `MeasureClient` already has typed outcomes and loss reasons. Classify
  locally after existing request, identity, generation and access checks.
  Combine preview and part cautions with the measurement summary so
  one result cannot raise several alerts. Keep `MeasureWire`, roles,
  preview timing, values, XML and selection behavior unchanged. For
  a failed From replacement, reserve UTF-8 room for both the label and
  ` Previous parent kept.` before fitting the sanitized reason. Only
  show the hint when the existing retention check succeeds.
- `ReportClient` already distinguishes notice, denial, delivery failure
  and copy. One exception is `ContentReports.Errors`, which currently
  returns a problem for an empty list. Give that outcome an explicit
  empty result and append one ticketed `ReportPacket.Empty` kind to
  `ReportWire`. Reuse the current request envelope with no payload.
  Only accept it for a matching, current, authorized Errors request
  before any parts. Clear pending state before displaying the local
  neutral message. Preserve all existing packet numbers, budgets, error
  handling for real problems, and supersession across report and pin
  requests. Never send an empty report to the clipboard.
- When a matching report denial arrives with a request pending and
  the player is still a non-admin, clear that request before showing
  the refusal. A duplicate must stay silent and promotion must not
  produce a timeout for that refused request. If already promoted,
  ignore the old denial without consuming the current admin request.
- Keep one chat label and at most one alert per outcome. Error takes
  precedence over warning. Preserve existing permission checks, no
  input echo, per-session refusal gates, switch-independent delivery
  and the single startup hint. A renderer failure cannot retry a command,
  clear a selection, interrupt a copy or suppress the chat response.

### Draw one local notice

The installed `Content/Data/Fonts.sbc` defines Red and White but no
amber font. `IMyUtilities.ShowMessage` takes just sender and text.
Keen's scripted colored chat broadcasts before filtering the recipient.
Retain local `ShowMessage` and draw the alert using the already deployed
[preview text API](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Game/Authoring/MeasureHud.cs).
No Text HUD API dependency, font pack or new network traffic.

Use one session-owned slot on machines with a local client. Display
only a fixed short caption. Draw the White font with a black shadow,
red (227, 65, 65) or amber (255, 207, 100). Following the offline
conflict test, center both captions in the lower half of the viewport
(50% across, 75% down), clear of the preview labels and paste reminder.
Fit to viewport size and offset. Check both resolutions in game.
Use ASCII punctuation if a glyph is unreliable.

Keep the latest alert for 180 simulation ticks (about three seconds).
A new alert replaces it. Neutral responses do not renew it. No queue.
Draw with full or light HUD only. Missing camera or font suppresses
drawing. Time still elapses while hidden. Clear on unload or replacement
of the local session. Use the existing tick counter, a separate guarded
draw branch before the signal early return, and no work proportional
to world size. No dedicated renderer. No idle text measurement,
drawing or per-frame allocations. Keep clipboard confirmations separate.

## 2. Show the effective setting first

Use the shared `SettingsService.Row` and state formatting for queries,
group copies and the full list. Examples below show the value portion.
Keep the existing description, units, timing, default, allowed range,
related keys, warnings and log health wherever already supplied.

```text
Signals.Enabled = true (world)
Signals.Enabled = false (default)
Director.RunIntervalTicks = 60 ticks (default, pending 120 from world)
Director.Enabled = false (temporary, saved true from world)
Director.Enabled = true (temporary, matches world)
Director.RunIntervalTicks = 60 ticks (default, invalid override)
```

- When running and saved agree, show the value once with its source.
  Keep an explicit world override equal to the default distinguishable
  from a reset. Keep the independent catalogue default in reference
  text. Apply this to both booleans and numbers.
- Read director and signals through their live getters. Preserve
  temporary director state even when equal. Show both values on
  divergence, including a failed live switch. If live state is unknown,
  say unavailable and label the saved value for next load. Never invent
  a running state. Preserve the invalid-override flag on the saved side.
- Compare world-load values **and sources** against the startup
  snapshot. For a source-only change use e.g. `60 ticks (default,
  pending source world)`. Do not show a pending change after reload.
  Preserve next-scan timing. Use the accepted file snapshot, without
  rereading XML on queries. Keep invariant formatting and existing
  redaction. Avoid repeating the unit or timing.
- Preserve edit and reset behavior, including no-op retries, hot
  application, temporary switch clearing, save-before-activation,
  conflict detection and recovery. Keep old → new and timing on writes.
  Leave the short `/sy director` status and settings XML format alone.

## 3. Add the diagnostics alias

Add optional alias metadata to `CommandDefinition`. Register `diag` on
the existing diagnostics definition. Resolve it in `CommandCatalogue.Find`
with the same ordinal case-insensitive, unquoted matching as canonical
names. Validate names and aliases together for invalid words and
collisions. Keep one kind, rank, synopsis, permission and copy form.
Keep `Names()` canonical for unknown-command hints. Render the alias
from metadata on the same generated help line, for example
`/sy diagnostics (clipboard, alias /sy diag)`. Include both examples.

Both spellings must produce `ReportOperation.Diagnostics` with no
selector, via the same private report request and authorization.
Reject extra words, quotes around the keyword and partial names.
Preserve existing syntax for all other commands and ordinary chat.

## 4. Count accepted content

Keep the registry summary, mod order, definition grouping, qualified
keys, source paths, inline ownership and rejection details in
`ContentReports.Inventory`. Add compact counts on the existing active
definition rows. Examples for the unextended example mod follow.

```text
ScrapyardExample/BasicLoot           3 rules, 5 block selectors  Scrapyard/Loot.xml
ScrapyardExample/SettlerStories      2 datapads  Scrapyard/Stories.xml
ScrapyardExample/StripLegacyHelpers  3 rules (2 remove, 1 clear)  Scrapyard/Manifest.xml
ScrapyardExample/FarmAnchors         4 entries  Scrapyard/Structures.xml
ScrapyardExample/Farm                1 anchor, 3 slots  Scrapyard/Themes.xml
```

Read final surviving definitions by qualified key after validation,
owner checks and extension merging. Sum the remaining loot rules'
block selector counts. Count each datapad once regardless of weight.
Split processing totals into block-removal and inventory-clear rules.
For pools count direct entries once each, including inline and nested
references, excluding the weight of nothing. Never expand nested pools.
Count a theme's anchor separately from its surviving slots. A slot
with a quantity range counts once. Use singular and plural correctly.
With the example add-on loaded, expect five entries in FarmAnchors
and four numbered slots plus the anchor in Farm.

Keep totals on the owning definition. Preserve applied, skipped and
empty extension rows without counting contributions twice. Include
direct counts on existing generated pool rows. Keep structures,
profiles, rejected and skipped rows unchanged. Use `ReportText.FileLine`
with controlled prose and a separately validated filename. Retain
inventory caching, safe relative paths and the 240 KiB all-or-nothing
limit. Do not load prefabs again or change validation or placement.

## 5. Verification and acceptance

1. **Focused tests.** Cover all severity branches above, a normal
   success, an empty error list, pending and stale replies, invalid
   empty envelopes, copy failure, reentrancy, async spawn completion,
   and denial before parsing. Exercise a tagged-looking ID, UTF-8
   boundaries, topic packing, continuations and the exact refusal.
   Run the same ticket and refusal cases through local and remote
   acceptance, including synchronous send failure after a valid answer.
   Test duplicate report denials, reentrant requests and promotion
   before and after a refusal. Retain the already-promoted timeout test.
   Verify the retained-parent hint survives a 1,983-byte multibyte
   reason without clipping a character or exceeding the body limit.
   Prove one alert, expiry at ticks 179/180, replacement, hidden HUD,
   unload, no dedicated draw, and isolated presentation failures.
2. **Queries and reports.** Exercise all 32 rows through the single-key
   and list paths, including grouped output and source-only reset.
   Check temporary matches, fallback, unavailable services and failed
   activation. Update exact help, parser examples, invalid alias cases
   and clipboard transfer tests. Compare typed requests, not volatile
   session ticks. Test the five example rows, merged and pruned entries,
   zero/one/many counts, generated pools, safe Unicode filenames and
   report overflow. Keep existing inspection snapshots unchanged.
3. **Game suite.** Extend the existing command, settings, report and
   measurement cases with captured feedback for local host and guest
   paths. Include the alias, actual example plus add-on counts, conflict
   refusal, clean errors response and copy once. Run the analyzer,
   schema checks and full two-start dev suite using the
   [verification procedure](2026-12-15-phase-11-handoff.md#evidence-and-player-testing).
   Retain both run IDs, matching logs, manifests and results. In
   scratch copies remove one guard per feature and demonstrate that
   the intended tests fail. Check idle and visible draw allocations.
4. **Stock client.** In disposable worlds on host and dedicated guest,
   check a red refused edit with an external file conflict, an amber
   warning using `/sy settings Director.MaxClustersPerArea 0` and reset,
   and a normal success. Restore the conflict fixture before the warning
   check. Inspect contrast, positioning and expiry with previews, signals
   off and on, light/full/hidden HUD, and a clipboard reminder. Confirm
   unchanged clipboard for chat, both diagnostics spellings copying once,
   matching query and report values, content counts and non-admin denial.
   Use the existing Workshop procedure and obtain separate package
   approval before any upload. Record untested multiplayer cases.
5. Update the design, command examples, implementation notes and
   hand-off with verified results. Obtain a fresh independent result
   review before requesting code and documentation commits.
