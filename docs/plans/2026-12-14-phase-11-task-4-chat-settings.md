# Phase 11 Task 4 — Edit world settings from chat

**Reviewed by Fable 5.2 and approved by Hendrik, 2026-12-14.**
Base `9ef16ab`. This plan
includes the recovery and test clarifications from the re-check.
Follow the
[phase contract](2026-12-14-phase-11-authoring-and-settings.md#task-4--edit-admin-world-settings-from-chat)
and [working agreement](2026-12-14-phase-10-handoff.md#working-agreement).
Read the [command catalogue](../Scrapyard-Implementation-Notes.md#phase-11-task-3b-command-metadata)
and [world storage](../Scrapyard-Implementation-Notes.md#phase-11-task-3-world-storage)
results. Paths below are relative to the core script folder unless stated.

## What the admin sees

Use the existing private `SY` chat path. No new channel, automatic
clipboard operation, settings reload, content edit or separate save
command. An explicit value writes the admin's world XML, including
an explicit value equal to the default. Reset removes the override.

| Input | Result |
| --- | --- |
| `/sy settings` or `/sy settings 2` | First or requested page of all world keys in catalogue order. |
| `/sy settings Director [page]` | Only that group, starting at page 1. |
| `/sy settings Director.Enabled` | Read the live state and the saved startup value with source. Identify a temporary switch or unavailable director. |
| `/sy settings Spawn.SamplesPerTick 497` | Save the override. Report the active value and the value for next load. |
| `/sy settings Director.Enabled false` | Save the startup value and switch off now if the director is available. |
| `/sy settings reset Director.Enabled` | Restore the built-in startup state and apply it now if the director is available. |

Use ordinal case-insensitive lookup for groups and full keys in chat.
Show canonical spelling. XML spelling remains exact. A page is a positive
ASCII decimal integer. Reject zero, signs, overflow and pages outside
the list. Recognize a full key before interpreting a following number
as a page. An unquoted `reset` takes exactly one full key. Use the
existing tokenizer for quoted values and `Setting.Apply` for scalar
syntax including lowercase booleans. Reject empty values, extra words,
unknown keys, content fields and explicit get/set verbs. Never treat
a missing reset target as a group. Give one short remedy.

- Page size six. One summary with group or scope and page count,
  then one row per key with value, units and application point. Mark
  pending differences. For deferred features show `edit XML while stopped`
  in the list, detail and write refusal. A single-key query gives the description,
  active and saved values and sources, permitted values, default,
  partner and timing where relevant. Collapse identical facts.
  Distinguish invalid inputs that fell back from effective overrides.
- On a change, state the key, previous and new value, source and
  application point. Use `saved for next world load` and show the
  active value for deferred changes. On a no-op say what already
  holds. No raw XML or storage paths in chat. List and detail use
  `CommandWire.SendLines` with the Task 3a byte and heading rules.
  Keep the existing input packet and ticket limits.
- Extend the Task 3b metadata model to express alternate forms for
  one command. Reuse shared keys and the settings catalogue for types,
  units and constraints. Give the three forms separate synopses in
  compact help. Preserve all existing rows and the single-message
  496-byte ceiling for this set.

```text
/sy settings [group] [page]
/sy settings <key> [value]
/sy settings reset <key>
```

## Server state and application

Keep the admin check before decoding in `CommandServer.Receive`.
Extend `Engine/Commands`, `Game/Commands/CommandServer.cs` and
`Game/ScrapyardSession.cs`. Pass a per-session settings service to
the command server. A test-built server without the service reports
unavailable settings. If engine startup failed and there is no command
server, preserve the session's existing `NotRunning` response.
Never read world storage on a remote client. The host uses the same
server service and existing direct reply. Serialize edits on the game
thread. Put the reentrancy guard in the shared service so two callers
cannot interleave edits. Complete or reject each operation once before
accepting another write. Release session state on unload.

Keep three distinct things in `Engine/Settings`:

1. The last accepted file with its exact bytes, BOM, source text and
   resolution, updated only after verified persistence.
2. The active values and sources for running consumers. Make a
   separate typed copy at load using the catalogue accessors.
   Never mutate a file resolution through a service reference.
3. A fresh proposed file and resolution per edit. Start from the
   accepted XML and its explicit inputs. Validate the entire candidate
   through `WorldSettingsReader`. Never serialize all effective defaults.

The [timing table](2026-12-14-phase-11-authoring-and-settings.md#when-changes-take-effect)
and the existing 32 definitions determine application.

| Keys | Task 4 behaviour |
| --- | --- |
| 25 world-load fields | Persist for the next load. Do not change running jobs, checks, tracking, loot or validation. |
| `Director.Enabled` | Persist for the next load. If the director is available, also apply immediately and confirm the actual state. A saved write or reset clears any temporary choice even when no bytes changed. |
| Four signal ranges and timers | After verification copy the four values together into the shared active signal settings. They take effect at the next scheduled 120-tick scan. |
| `Signals.Enabled`, `Logging.Debug` | Readable. Reject chat writes and resets before touching storage until Tasks 5 and 6 respectively. Only the signal switch needs the new protocol. Manual XML behaviour stays as in Task 3. |

Record successful temporary `/sy director on` and `off` requests
explicitly, even when they equal the saved setting. Unrelated edits
leave that choice alone. When available, set and read back
`Director.Enabled` even on a no-op. On a mismatch report the actual
state and the saved value. A repeat request retries the switch without
separate retry state. Never claim live success based on the file alone.

**Hendrik's decision.** If the director failed to start but the
settings service is running, allow a verified save or reset of
`Director.Enabled` under the same XML and storage rules. Report the
saved value and source, `saved for next world load` and
`Director unavailable this session.` Show that distinction on reads
and no-ops too. Never create or restart the director or bypass the
table checks. The temporary `/sy director on` and `off` commands still
report that the director is unavailable and never write settings.

Validate both coupled pairs. Reject both a write and a reset that
would force pair fallback. For deferred director distances compare
against the saved partner, since both activate on load. For signal
timers validate the complete pair before each copy. `SignalScan` and
`SignalServer.Sample` read ranges and timers only during the scan.
Registration reads only `Enabled`. No queue is needed. A query shows
the latest verified settings and says `next scan`. Several edits before
one scan take effect together using the last verified values.
When an edit or reset increases discovery range warn that newly
discovered sites stay discovered. Include the warning on reads.
Retain relevant catalogue warnings, including discovery beyond visible
range. Preserve pulse origin, delivery refresh and shared discovery
when signals are disabled. Reuse `SignalServer`'s display comparison
and the existing `SignalView` clock. No change to switch registration.

## Preserve the XML

Extend the anchored, forward-only scan in `WorldSettingsReader.cs`
to expose source offsets for the root, groups, scalars and direct
child comments to a focused text editor. Reuse the same tokenizer and
well-formedness gate. Never search for tag text globally. Treat a
comment as a replaceable slot only when it exactly matches the
generated `SettingsTemplate.Example` for this key in its own group.
Ignore lookalikes in other groups, other comments and processing
instructions. Multiple candidate slots for an absent setting are
ambiguous. Refuse the edit and ask the admin to keep one example
while stopped, then reload.

- Check that encoding the accepted text with its original BOM flag
  reproduces the retained bytes. Compare parsed, typed values. If an
  override already has the requested value, keep its original spelling
  and whitespace (`0.40` and `0.4` are equivalent). A default with no
  override still needs an explicit write. A real change uses
  `Setting.Format` after parsing, including for `1e3` and `" 497 "`.
- For an active scalar replace only the non-whitespace value, keeping
  leading and trailing XML whitespace inside the tags. Prefer the
  active scalar over a commented example. On first write to an absent
  key replace its exact generated example if present. A fresh template
  must round-trip byte for byte.
- Reset of an absent override leaves the bytes unchanged. For an
  active element with no canonical example, replace the element with
  the canonical commented default. If an admin kept exactly one
  example and added the active element separately, remove just the
  active element on reset, leaving the example and surrounding bytes
  intact. For multiple matching examples refuse that reset with
  `Keep one example for <key> while stopped and reload.` Test all cases.
- Append a missing field with its documentation at the end of its
  group. Append a missing group containing the documented field at
  the end of the root. Reuse the template's comment
  renderer. Expand self-closing root or group tags when necessary.
  Preserve surrounding text, comments, declaration, original BOM
  and line endings. Use nearby indentation and line endings for new
  rows with the template style as the fallback. Preserve UTF-8 bytes
  outside the edit, including non-ASCII text.
- **Hendrik's decision.** Any error in the loaded settings XML blocks
  all settings writes and resets, including unrelated keys and no-ops.
  Keep reads available. Tell admins to correct the file while stopped
  and reload the world. Preserve Task 3's tolerant loading. Ordinary
  tuning warnings alone allow edits.
- Require a readable supported file, `CanWrite`,
  `Resolution.Log.ErrorCount == 0` and no pair fallback. Track it in
  `SettingsResolution` because `Pair` currently logs a warning.
  Never infer it from diagnostic text. Unknown groups or keys, stray
  root text, duplicates, scalar markup, invalid values and invalid
  pairs all block edits. Refuse malformed, newer, missing-after-load
  and oversized files. Apply the same checks to candidate XML.
  Rejecting a bad candidate leaves the accepted file eligible for
  the next valid edit.
- Reparse the candidate before writing. Check the requested value and
  explicit source or reset, all unrelated supplied inputs and origins,
  pair validity and the 65536-byte ceiling including BOM. Never let a
  fallback look like success. Reject ambiguous source spans.

## Verified storage and recovery

Use `Game/Settings/GameSettingsFile.cs` for named world-storage I/O
and supplied operations in pure tests. The installed 01_211_019
`IMyUtilities` exposes binary read, write, existence and delete, with
no atomic replace. The writer truncates on open. Keep the Task 3
creation safeguards and core calling type. Reserve two plain XML files
beside `ScrapyardSettings.xml`. The `.bak` suffix holds the previous
accepted bytes and `.pending` holds the proposed bytes. Apply the same
size, UTF-8, document and safe-edit checks to each before trusting it
for recovery. No world ID, binary envelope or external path.

### One completeness check for both tables

Use the same classification for readback and startup. A **complete**
settings document is within 65536 bytes including any BOM, decodes as
strict UTF-8 after removing one optional BOM, passes the Task 3 XML
well-formedness gate and passes the anchored `Scan` as one entire
`ScrapyardSettings` document through the end of the input. Check this
before version, schema and value validation. A wrong `Version`,
unknown key or invalid pair can therefore be complete but unsafe to
edit. Closing the root alone cannot establish completeness.

A **confirmed partial write** is a present, readable, strict byte
prefix of a verified file that fails this completeness check because
the bytes end early. Compare bytes first. Zero bytes, a split UTF-8
character and a cut inside a trailing comment or processing instruction
can qualify. Losing only trailing whitespace leaves a complete file.
Missing files never qualify. A wrong root, DOCTYPE, unsupported
encoding or oversized main is outside the supported gate. Preserve
it for manual inspection, never restore over it or clear pending on
its strength. Reject DOCTYPE before deserialization. If classification
is uncertain, treat the case as unresolved.

### Commit one edit

1. A query reads memory only. For any otherwise valid edit, including
   a no-op, first read the main file and compare exact bytes with the
   accepted snapshot. On an external difference say
   `Settings file changed. Reload the world to adopt it or restore the previous file and retry.`
   Refuse missing or unreadable data. No-op edits never open a writer.
   Consecutive admins edit the last verified revision.
2. Before a real change require no outstanding pending file. Write,
   close and verify the backup, then write, close and verify the
   pending XML. Check the main bytes again immediately before opening
   the main writer. A failed preparation never writes the main file.
   Remove only this operation's pending file if it was created and is
   known to belong to the attempt. Preserve the backup. Failure to
   clean up blocks edits until a restart. External writers can still
   race the final check. Require manual edits while stopped.
3. Write the proposed bytes and close. Even if opening, writing or
   closing reported an exception, reread the main file. If necessary
   retry a failed verification read once. Log the operation and
   exception type. Never expose private paths or file contents in chat.
   Use the following outcomes after attempting to open the main writer.

| Main readback | Action |
| --- | --- |
| Exactly proposed bytes | Commit, even after a reported exception. Publish the verified snapshot and apply the setting. Never roll back a verified candidate. |
| Exactly previous bytes | Report failure. Leave file and active state unchanged. |
| Confirmed partial write of the proposal | Only after a writer was obtained, verify the backup still matches the previous bytes. Restore those bytes once and verify. On success report the failed edit and recovery. |
| Missing, inaccessible, different, or unverified recovery | No further main write. Keep both recovery files, keep active values unchanged, warn that disk state needs inspection and block edits. |

Never roll back over a different complete document. Before a restore
recheck that the main file still contains the bytes just classified
and that the recovery
files still match the verified copies. Treat any change or failed
read as unresolved. For resolved outcomes remove the pending
file and check absence, retaining the backup. If cleanup fails, report
the actual outcome plus the cleanup failure and block further edits
until restart. A committed edit stays committed. Failure to return the
chat response does not reverse a verified write.

### Restart after interruption

**Hendrik's decision.** Automatically restore only a confirmed partial
write of either recovery file. Both recovery files must independently
pass the safe-edit checks. Inspect pending state before first-use
creation. Apply the rows in order using the shared completeness check.
Repeat the same byte rechecks before restoring as during an edit.

| Main | Pending | Backup | Startup action and edit permission |
| --- | --- | --- | --- |
| Any | Confirmed absent | Any | Normal Task 3 load or first use. Edits follow the safe-edit rule. Never restore solely from a backup. |
| Complete, including a manual replacement | Readable, complete or partial | Any | Keep main, including when it equals the previous or proposed file. Clear stale pending, retain backup. Edits follow the safe-edit rule if cleanup succeeds. |
| Any | Presence uncertain or unreadable | Any | No creation or repair. Load main if readable, otherwise use defaults. Preserve both sidecars and block edits. |
| Missing or inaccessible | Present | Any | No creation or repair. Use defaults, preserve both sidecars and block edits. |
| Confirmed partial write of either file | Valid proposal | Valid previous file | Restore the previous bytes from backup once and verify. On success report recovery, clear pending, keep the backup and allow edits after cleanup. On failure retain both files, block edits and use built-in defaults if no verified main is available. |
| All remaining incomplete or damaged states | Present, including partial | Any | Leave all files untouched. Use defaults, preserve recovery evidence and block edits. |

A crash while preparing a sidecar leaves the complete main in charge.
A crash during rollback can leave a strict prefix of the backup.
A complete third version always wins over a stale proposal. Use the
Task 3 absence checks for each named read. If cleanup fails, retry
resolution on the next load. For blocked states, tell the admin to
stop the world, keep copies of all three files, restore or correct the
main, remove the pending file and restart. To regenerate deliberately,
remove both main and pending while stopped. Backup alone does not
prevent template creation. Test each row, stale cleanup, failures at
each rollback step and both manual recovery routes.

After verified recovery log `Scrapyard: settings: restored verified backup`.
After clearing a stale pending file beside a complete main log
`Scrapyard: settings: cleared stale pending file`. Keep actual failures
and blocked states visible in diagnostics. Exercise failure injection
and blocked startup states in unit tests. Do not weaken the Torch
runner's existing settings error and warning checks.

## Checks and delivery

- Unit tests under `projects/ScrapyardUnitTests` cover parsing,
  alternate forms, examples, concise output, casing and quoting,
  page bounds, empty and extra arguments, all 32 keys, timing,
  conflicts, no-op resets, temporary switches and runtime failures.
  Extend the independent form matrix, generated help assertions,
  existing unknown-command errors and the 1983-byte reply tests.
  Preserve unrelated-input suppression behaviour, permissions,
  ticket routing and late answers. Exercise two simulated admins,
  stale files, reentrancy, reads with zero I/O and denied requests
  with no changes or information disclosure.
- Cover editor boundaries, mixed line endings, BOM, manual notes,
  escaped text, fake elements in comments, empty and missing groups,
  repeated changes, reset of the final field, warning-only documents,
  all refusal cases, UTF-8 and size boundaries. Inject failure at
  backup, pending, open, write, close, readback, rollback and cleanup.
  Restart from interrupted snapshots at each stage. Include a split
  inside a multibyte character, an empty main, a complete root with
  only trailing whitespace missing, cuts inside trailing comments and
  processing instructions, a prefix unique to a rollback, an invalid
  backup, a damaged proposal and a manual replacement. Cover wrong
  root, unsupported version and DOCTYPE with pending present.
  Verify changed-file recovery by both restoring the accepted bytes
  and reloading.
- With the director absent, test reads, a save, a no-op and a reset.
  Verify the next-load value and source on each fresh load, no live
  activation and no success on failed persistence. Check that temporary
  switches still leave the file alone and XML errors still block edits.
- Drive the real director and scan with supplied operations. Cover
  delayed and rapid edits, delivery to simulated clients, timing and
  range changes, unchanged pulse origin, and permanent discovery
  after increasing and then reducing range, even with both switches off.
- Extend Torch's `settings-first`, `settings-second` and `commands-spawn`.
  Exercise the real session's `Commands.Run` and world storage. For
  guarded `Receive` calls build a second command server with supplied
  admin predicates sharing the session's settings service. Keep the
  real sender-zero refusal check. Do not elevate sender zero.
- In `settings-first` assert creation, zero overrides and exact template
  bytes before any edits. Exercise a write/reset round trip, temporary
  director changes and a saved reset that restores the director. Then
  save `Director.MinGridClearance` 321 and `Spawn.SamplesPerTick` 497.
  Set `Director.MinPlayerDistance` to 2400 and reset it last. Check
  active services retain startup values. Construct expected bytes
  independently from the pristine template using literal replacements
  of the two example rows. The backup must have the same two overrides
  plus the 2400 override. Later cases must leave both files unchanged.
  Restrict the settings checks in `commands-spawn` to reads,
  refusals and permission guards. A successful write followed by a
  reset there would change the backup.
- In `settings-second` check exact main and backup bytes, no pending
  file, the two explicit sources, the live clearance and sample budget
  and built-in minimum distance 2500. Limit these assertions to the
  settings files. The suite also writes its own results.
- In `tools/Run-Tests.ps1` replace the untouched-template assertion
  and fixture overwrite. After the first process exits require
  `PASS settings-first`, retain the edited main and backup hashes,
  leave them in place and verify them again after the second process.
  Copy `tests/settings/SecondStart.xml` to a separate test-only
  world-storage name before the second start. Exercise the same
  binary adapter and `SettingsFile.Load` on that existing file with
  the real deserializer. Assert BOM, exact bytes and text including
  the non-ASCII comment, both overrides, their values and sources,
  and no diagnostics. In `settings-second` use a separate service
  bound to that test-only file with its own backup and pending paths.
  Change `Spawn.SamplesPerTick` from 497 to 498, reset it to the
  commented default of 500, then write 497 again. Read back through
  world storage after each step and compare against independent
  literal replacements, including the BOM and `Épave` comment.
  Verify the original fixture hash after the run. Keep both starts,
  case lists, session names and log checks. Register any new cases
  in both lists. No test hooks in the production command syntax.
- Run `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590`
  against `SY-Torch-DevServer`. Require zero build warnings and errors,
  all tests and both starts passing. Baseline 3106 unit tests and
  41 Torch cases (35 + 6). Keep files unchanged during the run.
  Save output, report with run id, matching timestamped Keen excerpts,
  settings snapshots and hashes under `SY-Phase11-Work\Task4`.
  No Workshop update. Task 5 covers stock-client signal switching
  and Task 16 covers a real non-admin connection.

Get Fable 5.2's plan review and Hendrik's approval before committing
this plan on `master`. Implement, test and update design §9, notes,
roadmap, phase plan and handoff. Review the tested result independently,
fix findings, rerun affected checks and obtain approval before separate
local code/test and documentation commits. No push.
