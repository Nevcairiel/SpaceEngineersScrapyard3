# Phase 11 Task 6 — Diagnostics and logging

**Astra reviewed and re-checked the plan and clipboard amendment on 2026-12-15.**

**Hendrik's clipboard decision, 2026-12-15.** Copy complete inspections
and settings lists. Keep individual settings operations in private chat.
This supersedes Task 4's list paging when Task 6 ships.

Start on local `master` at `3eb34c5`. The [phase contract](2026-12-14-phase-11-authoring-and-settings.md#task-6--diagnostics-and-logging)
and [working agreement](2026-12-15-phase-11-handoff.md#working-agreement)
apply. The [Task 5b baseline](../Scrapyard-Implementation-Notes.md#phase-11-task-5b-valid-content)
is 3,350 unit tests, 41 Torch cases and 167 core files. Paths below
are relative to the [core scripts](../../mods/ScrapyardCore/Data/Scripts/Scrapyard).
Keep pure C# 6 decisions, snapshots, formatting and protocol checks in
`Engine`. Keep session access, storage, transport, HUD and clipboard
in `Game`. No content reload, new world setting, placement change,
handheld item or change to the cluster save format.

## 1. What an admin sees

Add syntax, effects, argument rules and examples to `CommandCatalogue`
and parse them in `AdminCommands`. Route each kind explicitly in
`CommandServer`. Its current final branch starts a spawn. Restrict
that branch to the existing spawn kinds before adding any new ones.
Keep the case, quoting, ambiguity and extra-word rules. Update
generated help and parser examples together.

| Command | Private result |
| --- | --- |
| `/sy director` | One summary, then at most one row for the requesting identity. |
| `/sy director on`, `/sy director off` | Existing temporary switch and one confirmation. |
| `/sy diagnostics` | Copy the runtime snapshot. |
| `/sy content` | Copy the content inventory in load order. |
| `/sy errors` | Copy validation errors and warnings. If empty, say so in chat and leave the clipboard alone. |
| `/sy show theme <id>`, `/sy show structure <id>`, `/sy show pool <id>` | Copy one complete definition, including its slots, applicable profile overrides and sources. |
| `/sy show slot theme <id> <anchor or number>`, `/sy show slot structure <id> <number>` | Copy one resolved slot. Use 1-based slot order after extensions. Only themes have anchors. |
| `/sy settings`, `/sy settings <group>` | Copy all 32 world settings or the complete selected group. |
| `/sy settings <key> [value]`, `/sy settings reset <key>` | Read, edit or reset a single setting in private chat. Leave the clipboard alone. |
| `/sy debug on`, `/sy debug off` | Persist the same edit as `/sy settings Logging.Debug true` or `false`. Reset through settings. |

**No paging.** Add a copy flag to `CommandForm` and use it in
generated help and dispatch. A command-wide `HelpNote` applies to
every form and cannot express the settings split. Carry the matched
form out of parsing. Mark the list form of `settings` for copying
and leave the key and reset forms in chat. Remove page arguments,
examples and parser state in
`CommandCatalogue`, `CommandDefinition` and `AdminCommand`. Reject
`/sy settings 2`, `/sy settings Director 2` and trailing `page <n>`
with a short private correction. A numeric value after a full key
is still an edit. Unknown groups must never fall back to listing
everything. Keep the 1,983-byte UTF-8 limit for chat replies.

Resolve IDs with `ContentLookup`, including quoted spaces, case and
qualified duplicates. Keep generated pools under their owning slot.
Reject missing, ambiguous or disabled IDs, unknown kinds and invalid
indices in private chat. No failed lookup, single-key operation,
debug switch, help or director command may change the clipboard.
Do not introduce a `director copy` form.

For example, with another player's job running, send one chat item.

```text
SY: Director on, 1 active job
You: 4210/6000 m, cooldown 42 s
```

With no requesting player show only the summary. Do not select
someone else or dump job information. Show a short unavailable reply
when the director could not start. Count remaining work even when off,
since a started spawn can finish. Use the connected requester's
identity, independent of body availability. Prefer a relevant blocker,
current job state, wait or cooldown over historical outcomes. Never
include another player's name or arbitrary failure text here.

## 2. Read once and render two director views

Refactor `Engine/Directing/DirectorStatus.cs`. Share progress and
state calculations between the short answer and a complete report.
Use the simulation thread and copy scalars and strings before any
send or callback. The short view only needs the requester and job
count. Avoid building a full report for chat.

- Read `ClusterTable.Now`, director settings, jobs, travel records and
  theme totals without advancing the director. Use a single roster per
  request, first human per identity, plus retained offline records for
  diagnostics. Sort identities and job IDs numerically, keys ordinally.
  Avoid pruning planets on read. `GameDirectorWorld.Planet` and
  `PlanetAt` currently remove closing planets. Share the lookup with a
  non-mutating path that skips them. If the director world is missing,
  still list connected humans from the game roster and mark unavailable
  fields explicitly. Do not create travel records or query terrain.
- Use `Travel.AlongSurface` and the same eligibility comparison as
  `Travel.FarEnough`. Keep absent, invalid and other-planet points
  distinct. Show integer metres for whole triggers. For fractional
  triggers retain the configured precision using the settings formatter.
  Below the trigger, round progress down to whole metres, for example
  `6000/6000.004 m`. Once reached, show at least the exact trigger.
  Round time remaining up at
  60 ticks/s. Test immediately below, at and above 6000.004, sub-metre
  triggers, exact integers and non-finite measurements.
- For each job report ID, player, state including finishing or spawning,
  theme if selected, seed, candidates against limit, samples and any
  failure. Include connected and offline players' progress, timers and
  outcomes. Take `ThemeCount.Spawned` from the anchor landing and add
  one attempt per still-listed job with a theme to `ThemeCount.Attempts`.
  `Director.TakeOut` counts those only on removal. There is also a tick
  between `SpawnJob.Outcomes[0] == PieceOutcome.Added` and the director
  recording that landing. Expose a read-only check inside `Director`
  using `HasLanded` and the flight's `Landed` flag. Add a provisional
  spawn only in that gap. Never call `TryLand` from a query. Update
  the old finishing-job test that currently expects 0 of 1 in that
  window. Assert 1 of 1 before and after the next tick, including
  a child still building. Test failure, cancellation, no selection
  and exclusion of manual work.
- Include live and remembered ended clusters, separate counts of pending
  plans and running spawns from `Game/Spawning/SpawnRunner`, and
  `LootQueue.Pending`. Expose read-only counts. Include signal switch,
  registrations, confirmations, rejected packets, selections, live set
  deliveries, failures and overflows. Count a set only after every part
  was accepted for sending. Distinguish sends from client application.
  Report current debug and log state, warning counts and recent warnings.
- Include session tick, current budgets, last and peak sample work charged and
  blocks started per update, and operation totals where available.
  Collect at existing accounting points without new scans or changes to
  the shared work budget. Label units, session totals and snapshot tick.
  Keep all available sections when one service is off, absent or fails.
  No eight-player, twenty-theme-line or chat byte limit in the report.

## 3. Content, validation, inspection and settings reports

Build a read-only inventory after `OwnerCheck.Apply` in
`ScrapyardSession.BeforeStart`. Use the final registry for active
definitions. Keep the original load and post-owner messages once each.
No reloading, revalidation, prefab reads or random choices on a query.

- **Content.** Keep a small ordered record in `ContentLoader` for each
  participating mod, including missing IDs, duplicate losers, unreadable
  manifests and failures before merge. Ignore unrelated mods without a
  manifest. `ContentRegistry.Mods` omits whole failures and
  `LeftOutWithoutId` is only a count. Reconcile `ModContent.Written`,
  rejections, removals and surviving dictionaries by kind and qualified
  key. Preserve separate extension and lost-entry outcomes at the
  decision sites where the registry only retains a count or flag.
  List definitions by kind with totals, profiles, inline structures,
  added and skipped extensions, generated pools under their owners and
  rejected items with source and reason when known. Distinguish a
  rejected duplicate from its winner. Reconcile the summary's counting
  rules for disabled items and mods left out. Test a post-load owner
  rejection. Keep the six existing registry sections and their field
  snapshots intact.
- **Errors.** Group errors before warnings, with content, owner,
  settings and startup sources labelled, then preserve source order.
  Include mod, relative file, line, kind, ID, field, offending value,
  actual fallback and remedy when available. `ContentMessage.Text`
  is free text. At `Field.Report` and contextual checks retain missing
  details as optional diagnostic data at the source. Never parse prose
  to reconstruct a value. Preserve existing message order, text and
  deduplication, including edits to a grouped missing-mod message.
  Distinguish missing, empty and unknown. Reuse this error set for
  join eligibility after validation. Runtime warnings belong in
  diagnostics. A clean or warnings-only load never raises a join notice.
- **Show.** Use `ContentSchema.Find` in the right XML context for
  descriptions and units. Use the resolved definition and
  `ValueOrigins` for actual values, declaration and source location.
  Include theme signals and conditions, structure placement limits,
  frame, processing and loot including explicit empty overrides, pool
  entries, weights and slot placement, count and inheritance. Show
  structure loot and the separate default for a standalone anchor.
  Do not invent a final spawn-dependent choice. Use the
  [Task 5b fixtures](../../projects/ScrapyardUnitTests/Content/SchemaExamples/Origins.txt)
  to distinguish Station, Bay and Hut. Check cross-mod profiles,
  extensions and built-ins in Complete.
- **Privacy.** Share a safe renderer across all reports and lookup errors.
  Only allow logical filenames or validated mod-relative paths.
  Check every interpolated field, including names, bad values, outcomes
  and messages. Replace unsafe path-bearing values, control characters
  and line separators. Use fixed safe explanations for exceptions,
  keeping raw exception text and stacks server-side. Carry a safe
  reason separately from `PieceHandle` through `SpawnJob.Failures`,
  `PlacementJob.Failure` and `PlayerTravel.Outcome`. Check live and
  remembered failures for sensitive text even without a path. Apply
  the same rule to content loading exceptions and lookup failures.
  Check drive, UNC, rooted Unix, URI and traversal forms in text without
  breaking qualified IDs. Preserve valid Unicode. Do not export account
  IDs, connection tokens or raw log files.

### Definition and slot reports

Start with the type and qualified key, declaring mod, relative file
and selected profile. Group effective values by purpose with units
and sources. Follow with the overridden profile values, complete slot
details and a deduplicated source list. Use stable order and plain
text that can be pasted into a bug report. For example, an excerpt
from `/sy show structure Workshop/Station` follows.

```text
Structure Workshop/Station
  File              Scrapyard/Manifest.xml
  Prefab            Office
  Profile           Workshop/Low

Placement              Effective    Source     Profile value
  GroundOffset          0.5 m        Direct     0.1 m
  MaxSlope              20°          Direct     10°
  MaxHeightVariation    3 m          Direct     2 m
  Yaw                   45°          Direct

Slot 1  Workshop/Bench
  Profile       Workshop/Nearby
  Required      true         Direct     false in profile
  Count         1            Direct     1–2 in profile
  Chance        70%          Direct     50% in profile
  Spacing       2 m          Direct     1 m in profile
  Placement     Scatter 6 m, Yaw 45°
  Replaces      Scatter 5 m, FaceParent true

Sources
  Workshop/Low       Scrapyard/More.xml
  Workshop/Nearby    Scrapyard/More.xml
```

- `ValueOrigins` identifies the winner. Capture the selected typed
  structure or slot profile at resolution, even if every profile value
  is overridden. Follow `ValueResolver`'s choice of explicit profile
  before pool profile and qualify references in the declaring mod.
  Link inspection data to surviving definition and slot objects, so
  rejected slots and merged extensions cannot shift the association.
  Keep this data separate from public definition fields. Record authored
  yaw and explicit `ForceStatic="false"` at `DefinitionBuilder.AddStructure`
  before conversion to axes or fallback erases the distinction.
- Where a reader fills in a default, keep the presence of the authored
  attribute with the inspection data at parse time. This includes
  theme and entry `Weight`, pool `NothingWeight` and the placement
  attributes `OnGround`, `Yaw`, `FaceParent`, `Direction` and `Gap`.
  Preserve that detail on both slot and profile placements, including
  a profile placement replaced as a whole. Separate the source of the
  placement from the defaults of its attributes. Never infer presence
  from equality with a default.
- Show the supplied profile value alongside any direct replacement.
  Label an equal explicit override as such, including Hut's height of
  2 m. Distinguish omission from zero, false and cleared lists. Placement
  replaces the entire profile placement. Never fill missing subfields
  from the replaced placement or report the unused pool profile as
  another inheritance layer.
- Use one slot formatter for the theme anchor, all resolved theme and
  structure slots, and standalone slot reports. Include references,
  declaration, profile, extensions, conditions, count, chance, spacing,
  required flag, placement parameters and inline pool entries in order.
  Expand the owned slots once and identify referenced definitions by
  key. Avoid recursive expansion of the content graph.

### Settings reports

Replace `SettingsService.Page` and its six-row limit with a read-only
projection shared with single-key details. Enumerate `SettingsCatalogue`
in declaration order, grouped by section, with a case-insensitive
exact group filter. Show key, effective value, source, units, timing,
default and allowed range or choices. Include pending or saved values
and their sources when different, temporary director state, unavailable
services, pending scan behaviour, related keys and write restrictions.
Distinguish an explicit default from a reset. Use the live service and
last verified file in memory. Never open storage, call an edit path,
activate pending values or change settings when producing a report.
Keep reads available when validation blocks edits.

## 4. Join notice and explicit clipboard requests

Use a separate versioned channel **21341**. A source scan found no use
in this project's mods or probes. Chat uses 21337, signals 21338 and
the two standalone probes 21339 and 21340. These are project-local
assignments. Use a distinct signature and reject unknown versions.
Keep both existing wire formats unchanged.

Installed game code checked for planning in `..\SY-Phase11-Work\Task6`.
`MyModAPIHelper.MyMultiplayer` registers handlers on the update thread.
A local dedicated sender is zero. A local host request can arrive with
server direction and the local human's ID. Use the existing host check
and direct local reply pattern from `SignalLink`. Reliable send success
does not confirm receipt. `MyClipboardHelper.SetClipboard` returns void.
`MyAPIUtilities.ShowNotification` adds a local HUD notification.
Check the installed assemblies again for new calls during implementation.

### Registration and notice

1. Register the new handler before the first signal update. Retry
   listener failure independently. Unregister and invalidate all state
   on unload. Keep signal delivery and chat working if reports fail.
2. Expose the current connection GUID through narrow read-only access
   on `SignalClient` and `SignalServer`. Signal confirmation alone
   cannot prove the remote report listener installed successfully.
   After installing it and accepting signal State, send a fixed
   `Ready` with that GUID on 21341. Retry after 120, 240, 480 and
   then every 1,800 simulation ticks until a decision arrives or the
   key expires. Set the deadline before sending. A switch on the
   same key does not restart this exchange.
3. Gate the decision on matching Ready, confirmed current signal
   peer and completed validation, even with signals off. Keep one
   pending bit on the matching current or candidate peer if Ready
   beats Confirm. Ignore unknown keys and let the retry cover an
   early packet or a late server listener. Only the signal protocol
   promotes a candidate. Drop replaced or expired peers. Keep this
   logic outside the existing 24-line log cap and independent of
   `SetEnabled` clearing Confirm on a revision change.
4. Check current server admin rights and the completed startup errors.
   Cache a fixed notice or silent acknowledgement before replying
   privately with the matching GUID. A duplicate Ready can recover a
   lost reply. Rate-limit replies, recheck permission and downgrade to
   silent on revocation. Never upgrade a silent decision on promotion.
   Ready contains no command and grants no report access. For a live
   client accept only server direction and the current pending key.
   Consume the decision before displaying anything. Show once per loaded
   connection, even if timeout recovery creates another key during
   the same session. Reset on a true reconnect. No repeat on renewal,
   switch, respawn or promotion. Never touch the clipboard or clear
   a pending command. Use this exact private line.

   > SY: Errors found. /sy errors for details, /sy content for mods.

5. If startup cannot register, log the reason once and retain the
   existing unavailable response. Never fall back to unsolicited
   free-form chat. Test no errors, warnings alone, validation last,
   registration last, failed listener installation at either end,
   lost Ready or reply, permission change while waiting, forged or
   stale notice, recovery and reconnect.

### Report transfer

Use pure `ReportWire` and client/server state machines with supplied
transport and presentation callbacks. One small game adapter owns
the handler. Keep copy operations separate from chat tickets, which
are reused across a client session.

- Only a fully parsed, explicit copy command starts a request from
  `CommandChat`. Suppress the local echo. Send the operation enum,
  current connection GUID, increasing request number and fresh GUID
  on 21341. Select the destination by the successfully parsed form.
  Only `diagnostics`, `content`, `errors`, `show` and the list form of
  `settings` can start copies. A recognized settings key always stays
  on the ordinary command path. Keep chat pending state independent.
- Use typed request arguments. Diagnostics, content and errors carry
  none. Settings lists allow all groups or a single known group.
  Show carries a definition kind and ID or an owner kind, ID and
  anchor or positive slot index. Limit the entire request to 4,096
  bytes, validate byte lengths before decoding strict UTF-8 and
  reject unknown combinations, trailing data and out-of-range numbers.
  Validate selectors again on the server against the catalogue and
  active registry. Never transport raw commands, setting values,
  edits or resets through the report handler.
  Malformed chat follows the existing parser. A copy verb received
  on 21337 alone cannot authorize delivery. Return a short retry hint
  for that legacy route. Without a usable listener
  or signal key, give an admin a private unavailable/retry response.
  On every decoded request, bind all replies, including unavailable,
  busy, no messages, oversize and failure codes, to the exact operation,
  connection GUID, request number and request GUID. Keep the validated
  selector with that immutable request. Return lookup errors as bounded
  private status codes with safe details, never as report parts.
  Direction alone
  is insufficient because the game can relay a client broadcast with
  server direction.
- Check channel, direction and sender first. Recognize only the fixed,
  exact-size Ready envelope as non-command control traffic. Check
  admin permission before decoding any report request. Share
  `CommandServer`'s refusal set across both channels for the whole
  server session, including reconnects. Without parsing the denied
  request, send at most one fixed refusal keyed to the sender's
  server-known confirmed GUID. No report allocation. With no such
  peer, stay silent and leave the first refusal available.
- A refusal has no request ID. Display it only for a pending copy on
  the matching connection while locally non-admin. Never use it to
  complete or cancel a copy. Keep chat's pending state independent.
  On timeout discard the buffer and stay silent for a non-admin,
  including after reconnect. An admin gets a private timeout and
  retry hint even after a prior denial. Recheck server rights on
  every request so promotion works immediately. Preserve dedicated
  sender zero refusal and host handling.
- Accept work only for the current peer that completed its initial
  confirmation. Keep that fact for this connection separately from
  confirmation of the latest signal revision. A switch may clear
  `Peer.Confirmed` while the same peer remains connected. Validate signature,
  version, exact lengths, enum, nonempty IDs and strictly increasing
  number per connection. Allocate only after validation. Supersede
  older work from this connection, including when the newer answer
  is empty or fails. Keep one pending copy per client. Record it before
  sending. A synchronously completed request wins over a later false
  return or exception from that same send.
- **Proposed limits.** At most 4,096 bytes per reliable packet including
  header, 3,840 payload bytes, 64 parts, 240 KiB total. Include operation,
  connection and request IDs, number, total bytes, part count and
  zero-based index. Validate exact part sizes, including the final part.
  Bound the UTF-8 builder while rendering. Reject excess with a private
  explanation. Never send a clipped report. Cap the server at eight
  queued responses, one render per update and eight parts sent per
  update round-robin. Bound pending metadata too. Reject excess work
  promptly and rate-limit repeated requests per sender. Limit temporary
  allocations and measure the largest report on the game thread.
- Freeze a snapshot before sending. Recheck identity, connection and
  permissions before rendering and sending. Drop superseded or expired
  work. Update state before callbacks and avoid iterating mutable
  collections across them. A local host uses the same packet validation
  and reassembly through a direct reply. No broadcast.
- Accept parts only from the server for the exact pending request.
  Ignore unrelated or old packets. Accept valid reordered indices.
  Abort on a duplicate, mixed metadata or malformed matching response.
  Validate all size arithmetic before allocating. Join bytes before
  strict UTF-8 decoding so a character can span two parts. Reject NUL,
  empty payloads and invalid text. A fixed 600 simulation tick deadline
  starts at request time. Never extend it on receipt. Clear state on
  completion, cancellation, key change, disconnect or unload.
- Consume pending state before one local clipboard call. Recheck the
  local player and admin role. On normal return show one white HUD
  notification for five seconds, `Sent to clipboard. Paste to verify.`
  No echo in chat. On observable failure, show a private explanation
  and retry by repeating the command with a fresh ID. Never retry
  automatically or claim to know the previous clipboard survived a
  platform exception. Chat, notice, error and partial packets never
  reach the clipboard. Keep later camera and tool messages out of v1.

## 5. Logging and settings

**Proposed retention.** Keep two alternating world-storage files
`Scrapyard-A.log` and `Scrapyard-B.log`, one current and one previous,
up to 4 MiB each including the header. World storage follows the session
name and assembly, outside ordinary save backups. Opening a writer
truncates the file. Use the existing binary world-storage approach in
`GameSettingsFile` with UTF-8 text bytes. Read only bounded first-line
headers with a generation and session start. Write to the missing or
older slot, preserving the newest valid log. Follow the
[Task 3 absence checks](2026-12-14-phase-11-task-3-world-storage.md)
before creating a file. A negative existence check alone is insufficient.
If one header is torn, preserve the other valid log.
If reading fails or neither existing file can safely
be identified, leave them alone and report logging unavailable.
Do not rotate on save or settings changes.

- Create one guarded server sink in `ScrapyardSession` before loading
  settings. Keep its writer open. Bound line length at 8 KiB, escape
  newlines, mark shortened log entries, flush errors and header at
  once, flush other pending data at least every 300 updates, and flush
  and dispose after the other services during unload. Reserve the last
  512 KiB for errors and an exhaustion marker. Count omitted lines.
  On exhaustion or I/O failure stop the affected writes, report once
  in the game log and expose the condition in diagnostics. Do not
  reopen a truncated file or recurse through a failed sink. Test
  exceptions from opening, writing, flushing and disposal.
- Keep the existing game-log load summary, validation problems, service
  startup, operator changes, actionable warnings and guarded errors.
  Mirror summary, validation, warnings and errors to the world log
  even with debug off. Keep a bounded recent runtime warning list
  (32 entries, 512 characters each, plus total). Classify events at
  the source. Audit direct game log calls and injected callbacks in
  session guards, commands, tracking, spawn, loot, director and signals.
  Preserve private test sinks and error throttles. Never log report
  payloads. Storage failure must not change simulation, saving or
  command outcomes.
- Keep the world writer and counters on the game thread.
  `Game/Spawning/PieceHandle.Build` currently logs on a worker.
  Pass its exception to `Built` and record it exactly once before
  the discarded-piece early return. Test discarding a failed build,
  late callbacks, a throwing sink and teardown. No callback may write
  to a later session's log or interfere with releasing the prefab.
- Move routine placement, spawn, loot and verbose signal traces to
  debug in the world log. Preserve job/cluster IDs, player identity,
  qualified theme, seed, G17 site coordinates, candidate rejection
  reasons and final outcome. Emit attempts and successes for the
  affected theme when counts change. Aggregate repeated rejections
  by reason within a job. Avoid per-frame writes or formatting debug
  text when disabled. Keep independent director activity detection
  in the suite even when all normal job lines are quiet.
- Mark `Logging.Debug` chat-writable in `SettingsCatalogue`. Route both
  aliases to the same `SettingsService` edit. Only after verified save,
  restore the single field to `Active.Debug`, including reset and
  same-value writes. Have the logger consult that live flag. Cover
  immediate timing in edit replies, detail and list rows. Keep saved
  preference distinct from sink health. Report unavailable logging
  honestly. Preserve the 32-key schema, pending restart values,
  temporary director state, signal timing and recovery rules.
- **Proposed scatter warning.** Warn once per successfully parsed
  declaration in `DefinitionBuilder.Slots.Scatter` when the upper end
  of `Distance` exceeds 10,000 m, including profiles. This is a unit
  check for clearance between individual pieces. The shipped examples
  go up to 120 m. Give the owner, slot or profile, written range and a
  suggestion to check metres. No cap, rejection, reroll or extra
  warning per inheriting slot. Use one named threshold for the check
  and the schema description. Regenerate and verify both annotated
  XSDs per the [editor guide](../Content-XML.md). Keep acceptance and
  example XML unchanged. Test the boundary, a crossing range, an
  enormous valid value, malformed input and unaffected line distance.

## 6. Verification and delivery

Implement in the order above, with tests beside each change. Keep new
commands unavailable until their handlers are wired. Review these
boundaries before calling the task complete.

1. **Unit tests.** Update `CommandCatalogueTests`, exact help and
   parser tests, `DirectorStatusTests`, settings and content tests.
   Move detailed status assertions to snapshot/report tests. Exercise
   two requesters over the same state, more than eight players and
   enough long theme keys to exceed twenty old rows. Compare state
   before and after reads, including closing planets. Cover all five
   report families, redaction, clean and rejected loads, culture,
   no-op writes, denied edits, fallback, rotation and full disks.
   Retain the Task 5b snapshots. Compare registry output and message
   order with `3eb34c5` on clean and invalid inputs. Isolate the
   intended scatter warning and editor description changes.
   - Pin complete inspection output for Station, Hut, Bay, a pool and
     an extended theme. Compare each nested slot and anchor with its
     standalone report. Cover a discarded earlier slot, a placement
     replacement, explicit empty values and cross-mod pool profiles.
     Compare Yard's explicit `FaceParent="false"`, `Yaw="0"` and
     `Direction="0"` with in-memory variants omitting each attribute.
     Check both parent and standalone reports. Repeat for replaced
     profile placements and explicit default weights. Keep the
     checked-in XML unchanged.
   - Replace settings page tests with all 32 keys exactly once, every
     group separately, and values matching single-key reads. Verify
     zero storage calls. Reject old page syntax and test malformed
     groups, quoted IDs, duplicate IDs and invalid indices. Check
     numeric edits, resets and key reads still use only chat.
2. **Protocol tests.** Use two simulated admins and a visitor. Cover
   delayed and spoofed refusals after promotion, chat then copy and
   the reverse, silent visitor reconnect and real admin timeout.
   Switch signals during a multipart transfer and delay the new Confirm.
   The same connection must still finish its copy exactly once.
   Cover lost, duplicate, reordered, wrong-direction, spoofed, stale and
   mixed packets, reconnect, role change, expired registration, host
   re-entry, send exceptions, overlap, cancellation, exact capacity
   and one byte over. Include a split four-byte character, malformed
   UTF-8, false returns, a throwing clipboard and successful retry.
   Assert exact destinations, bytes, notification counts and no writes
   on every rejected path. Rerun the existing signal and command tests.
   Test malformed selectors and attempted writes over the report
   channel. Supersede one inspection with another ID, a group listing
   with another group, and a pending copy with a failed lookup.
   An unrelated key read or edit must leave a pending copy intact.
3. **Torch.** Update `commands-spawn` for help, the compact status,
   no requester, rejected forms, debug edits and ticket handling.
   Remove its assumption that debug is read-only. Exercise the real
   debug toggle and reset in `settings-first` before the existing
   final edits to preserve main, backup and second-start fixtures.
   The later `commands-spawn` case must use isolated storage for
   a successful ticketed edit. Even a toggle followed by reset on
   the real service would replace the backup verified on restart.
   Use isolated storage for destructive logging tests. Verify both log
   generations and first-session survival through the forced restart.
   Test graceful disposal separately. Add a dedicated report case with
   fake presentation and real game wiring. Register it in `GameTestList`
   and [InGameCases.txt](../../tools/InGameCases.txt). Keep sender zero
   denied. Use injected private sinks for expected failures.
4. **Runner.** Keep the existing start-line and error checks. Add an
   independent assertion on the session director's actual job starts
   in each empty-server session, including failures before theme choice.
   Record a monotonic count at job creation. Have the test mod emit it
   for the real session director immediately before each final result.
   Require exactly one zero count per start in `tools/RunChecks.ps1`.
   Feed missing, duplicate and nonzero evidence to the checker alongside
   clean two-start logs. Deliberately break an origin,
   authorization, report limit and activity check in separate scratch
   copies. Run the [two-start suite](2026-12-15-phase-11-handoff.md#evidence-and-player-testing)
   on the frozen intended tree only. Use `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590 -ServerPath D:\Modding\SpaceEngineers\SY-Torch-DevServer`.
   Save output, first and final results, run IDs, matching Keen excerpts
   for both starts, log files and hashes under `..\SY-Phase11-Work\Task6`.
5. **Player checks.** Follow the [player and Workshop procedure](2026-12-15-phase-11-handoff.md#evidence-and-player-testing)
   with disposable worlds and separately confirmed uploads. Check a
   local host and stock dedicated client, signals off and on, clean,
   warnings-only and deliberately broken content. Verify one notice,
   reconnect, no repeat across switches or renewals, a real visitor's
   refusal and promotion, and the previous clipboard after joining
   and checking status. Paste each report outside the game, including
   a parent with slots, a single slot and full and filtered settings.
   Verify legacy pages, lookup errors, reads and edits leave a known
   clipboard value intact. Compare
   multiline Unicode text, identify a bad value and compare a trace
   to the placed site. Check normal and minimal HUD and retry after
   a controlled failed handoff. Test concurrent admins when available.
   Record any unobserved multi-user behaviour separately. Restore the
   original configuration and stop both servers.
6. **Review.** Obtain independent Astra plan review and Hendrik's
   approval before the plan commit and implementation. After checks,
   update design, implementation notes, roadmap, phase plan, editor
   guidance and handoff. Supply evidence to a fresh Astra reviewer.
   Reviewers do not run the game or publish. Seek separate approval
   for code, tests and generated files first, then documentation.
   No push without a request.
