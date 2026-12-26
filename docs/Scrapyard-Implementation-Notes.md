# Scrapyard implementation notes

These notes distinguish findings from the installed game code, automated
test results and player observations. For the tested baseline
and next step, see the [handoff](Handoff.md).
The [design](Scrapyard-Reimplementation-Design.md)
also includes proposals for later phases.

## Logging (design §9)

- Game log: `MyLog.Default.WriteLineAndConsole(...)` (namespace `VRage.Utils`). Mods can use it:
  MES calls it. It also reaches the dedicated server console.
- The spawn runner writes its lines through the `log` it was given (phase 7 task 6): the
  session's runner into the game log (also when the log given is null), a case's runner
  into a list of the case. The piece factory's update writes through the same log. A job
  is named `cluster <id>, the theme '<key>' with seed <n>` (`the structure '<key>'` for one
  without a theme, `without pieces,` for a plan without pieces); a plan as `the theme
  '<key>' with seed <n> at <x> <y> <z>`. The errors, each `Scrapyard: error: <what> failed:
  <exception>`:
  - `planning <plan>`: the plan job threw. Its plan ends as not planned, its callback gets
    `planning failed unexpectedly: <type>: <message>`, the plans after it go on.
  - `a step of <job>`: the spawn job's step threw (a piece's start). The job is cancelled
    with `a step failed unexpectedly: <type>: <message>`, which the pieces it discards fail
    with and which is added once to its `Failures`; it leaves like any ended job, with a
    `not spawned` line for each failure. What a step had seen in the world stays tracked.
  - `cancelling <job>`: that cancel threw too; the job leaves the runner all the same. A
    piece whose discard throws within a cancel fails all the same, with `; discarding it
    failed unexpectedly: <type>: <message>` after its reason, and the pieces after it are
    still discarded or skipped (phase 7 review, `Calls.Each`).
  - `ending the plan of <plan>`: making the job of a planned plan threw. Its callback is
    called once, with neither plan nor job and `starting the job of the plan failed
    unexpectedly: <type>: <message>` (phase 7 review).
  - `cancelling <job> at the unload` and `ending <job> at the unload`: the runner's unload
    goes on with the next job.
  - `the callback of <job>` or `the callback of <plan>`: a callback threw; the others are
    still called.
  - `updating a piece of <structure key>` (the factory): a piece's update threw (its
    placeholder, its hold). The piece fails with `failed unexpectedly: <type>: <message>`,
    gives back a placeholder it took, has its grids closed and is let go; the other pieces
    are updated in the same tick. `letting go of a piece of <structure key>`: that threw
    too.
  - `the completion of the building of a piece of <structure key>` and `the arrival of a
    piece of <structure key>` (phase 7 review): the game's callback for a piece's grids
    threw in the piece. The piece fails the same way, `failed unexpectedly: <type>:
    <message>`, and its grids are closed (`closing a grid of a piece of <structure key>`
    for one that throws; the others are still closed). The arrival gives the placeholder
    back first thing, before anything that can throw, so it is given back once; and
    `PlaceholderPool.Return` frees a placeholder before it empties it, so one whose
    emptying threw would not stay taken for the session (the emptying,
    `MyPrefabDefinition.Unload`, only clears fields: read). These go through the factory's
    log, which is the runner's log from its first update on and the game log before.
  The tracker writes into the game log: `asking a grid for its owners failed` for one grid
  of its update, which goes on with the next and forgets the set either way. The session
  catches the tracker's and the runner's update each for itself (`the tracker's update
  failed`, `the spawns' update failed`) and logs the same exception again only when it
  changes or after 3600 updates, then as `failed <n> times since: <exception>`.
  The client's chat handler catches what its handling of a line throws and logs `taking a
  line of the chat` into the game log of that machine (phase 7 review).
  `ClusterTable` raises its events (`GridDropped`, `ClusterEnded`) from inside a change; a
  handler that throws no longer leaves the change half done: the table finishes it, calls
  every other handler due, and then the first exception leaves the table's method (phase
  7 review, `Calls.Each` in the engine). The runner, the factory and a piece write every
  line after the state it reports has changed, and through a guard: a log that throws
  loses its line and changes nothing else (phase 7 review; `clusters-tracked` runs two
  plans to their end with a log that throws for every line).
- Engine log file: `MyAPIGateway.Utilities.WriteFileInWorldStorage(name, typeof(...))`. It
  opens the file with `FileMode.Create`: **what was in it is gone**, every time. A log can't
  be appended to across sessions; either a file per session or reading the old text first
  and writing it back. The writer can stay open for the session; it buffers, so it is
  flushed after a line or a batch and disposed in `UnloadData`. While it is open the file
  can't be opened a second time for writing (phase 11).

## Admin commands (design §9)

### Phase 11 Task 6 diagnostics and logging

The [Task 6 plan](plans/2026-12-15-phase-11-task-6-diagnostics-and-logging.md)
was committed as `98b9135`. See [the command reference](Scrapyard-Reimplementation-Design.md#9-configuration-and-admin)
and [editor guide](Content-XML.md#inspect-a-loaded-world). Task 6 replaces
the Task 4 list pages and the long director chat display.

**Chat and reports.** The matched command form determines the destination.
Single-key reads, edits and resets stay in private chat. A numeric value
following a key still edits that key. The server rechecks group names,
IDs and indices. The report channel has no write operation.

- `/sy director` shares its progress calculation with `/sy diagnostics`.
  Progress rounds down below the configured trigger. A fractional
  trigger remains visible. Reads skip closing planets without removing
  them. The diagnostics count includes a successfully placed anchor
  even during the tick before the director records it.
- `/sy content` uses the registry after faction checks. `/sy errors`
  includes field inputs where retained and separates startup issues
  from runtime warnings. Exception details stay on the server.
  `/sy show` uses resolved objects, selected profiles and typed origin
  metadata. Presence flags distinguish explicit defaults from omitted
  attributes. See the [Station snapshot](../projects/ScrapyardUnitTests/Reports/Expected/Station.txt)
  and its [five companion reports](../projects/ScrapyardUnitTests/Reports/Expected).
- The report protocol uses secure channel 21341. The first signal
  confirmation establishes the report peer even with markers off.
  A matching early readiness message can wait on a candidate. The
  admin notice decision is cached independently of signal revisions.
  A reconnect starts a new exchange. The server shares the once-per-sender
  refusal with chat and checks access again before rendering and sending.
- Each copy has a connection key, fresh request ID, increasing number
  and operation. An incoming transfer must match the pending request.
  The server queues up to eight, renders one per update and sends up
  to eight parts per update. The client joins at most 64 parts of
  3,840 bytes before strict UTF-8 decoding. Pending state expires after
  600 simulation ticks. The local clipboard call returns no confirmation
  of the OS contents. A HUD notification asks the admin to paste to verify.

**Storage.** The two 4 MiB logs rotate on load using bounded generation
headers in binary world storage. Normal entries leave 512 KiB for
errors. Lines are limited to 8 KiB. Header and error writes flush at
once, other dirty writes within 300 updates. Graceful shutdown closes
the writer. Worker build failures reach the logger on the game thread.
`Logging.Debug` applies only after a verified save. A failed sink leaves
the preference intact. A scatter maximum above 10,000 m warns once per
declaration. Both generated schemas describe the warning.

**Automated evidence.** The evidence root is `..\SY-Phase11-Work\Task6`.
The development server used the disposable `SYTest` world.

- `Suite-20261215-113645` built without warnings or errors. All
  **3,473 unit tests and 42 Torch cases** passed. First run
  `2026-12-15T10:37:17.2623633Z` ended with `NEXT passed=36 failed=0`.
  Final run `2026-12-15T10:40:18.1120784Z` ended with
  `DONE passed=42 failed=0` and `RESULT: passed`. Both starts logged
  one director start and zero actual session jobs. The test world
  warned about trash removal on each start. The first run also logged
  the two expected abandoned placeholder spawns. No Scrapyard errors
  were logged. All 175 core file hashes held across both starts.
- The second start wrote generation 2 to B. Generation 1 in A still
  contained the debug toggle and reset. The main and backup settings
  hashes survived the restart. The dedicated report case exercised
  sender zero refusal and real session data with a private test sink.
  The synthetic maximum of 240 KiB took 4.91 ms to build and deliver
  in eight updates executed consecutively in a single test call. This
  includes the test loop and local reassembly and excludes networking
  and the system clipboard.
- Compared the Task 5b loader at `3eb34c5` with this build under `de-DE`.
  The three input sets contained 3,843, 191 and 2,283 cases, including
  invalid inputs. The first set was byte-identical. Four and six cases
  respectively gained the intended scatter warning and summary count.
  All other output, including message order, matched. See `Comparison`
  and `compare-verification.txt`. The XSD check passed for both copies.
- `Regression-113743` contains four separate scratch changes. Removing
  Station's height override failed four tests. Allowing a visitor past
  the first admin check and raising the limit to 65 parts each failed
  the targeted protocol test. Weakening the runner to accept a nonzero
  job count failed [the runner checks](../tools/Test-RunChecks.ps1).
  The intact checker accepted a clean pair and rejected twelve bad pairs.

**Independent review.** Astra checked the earlier `Suite-20261215-110511`
build. The revised build separates exception details from spawn replies,
aborts oversized matching transfers, normalizes validated file paths
and covers hidden separators. It records blocked settings recovery at
startup, distinguishes skipped extensions from accepted empty ones,
shows inherited signal fallbacks and preserves tiny probabilities.
The same synthetic handoff previously took 36.46 ms. A single pass
over the report text replaces repeated regular expression matching.

A fresh recheck found a path in manual spawn lookup errors and
additional invisible separators. The next changes share lookup
redaction, normalize relative paths and retain Unicode folder names.
They affect only `ContentLookup.cs` and `ReportText.cs` in the core.

**Offline player checks.** Hendrik loaded `SY11 Reports Local` with the
`Reports-02` core and the 21-file example. The client logged 14 structures,
five pools, two themes and no issues at 11:19:36. He confirmed the Farm
paste, then its third slot, Director settings and the complete list.
The game log records `/sy director` at 11:21:03. The world log retained
the command after exit. No clipboard payload appears in either log.

`SY11 Reports Warnings` and `SY11 Reports Errors` used the separate
`Reports-03` core during the initial player checks. Each world
adds a disposable fixture alongside the same example. The first
warning fixture lacked a `Data` directory. Keen's definition manager
reported six critical errors while the Scrapyard loader still read
the XML. Both fixtures now include a minimal definitions file.
The 11:23:54 reload had no engine load errors and one Scrapyard
warning about an empty extension. After another reload, both generation
2 and 3 logs remained. The error world loaded at 11:25:54. Scrapyard
logged one error, one warning and one disabled structure. Hendrik
confirmed the join notice and retrieval of the error.

**Readability follow-up.** The empty pool warning did not explain
which mod was trying to change what. `Reports-04` gives errors and
warnings the same numbered layout. An empty extension now identifies
the target, explains why it has no effect and suggests a fix. For the
rejected `Café` structure the report shows `MaxSlope = "fünf"` once
and gives the valid range in degrees. The original loader log remains
unchanged. See `Errors-report.txt` and `Warnings-report.txt` under the
evidence root for output from the formatter with test fixtures.
The next review verified the formatting and runner changes. It found
that some invisible Unicode characters could disguise a rooted path
and that scanning a complete row again could hide legitimate filenames.
`Reports-05` handles validated file fields separately from free text.
Tests cover punctuation, combining characters, emoji and invisible
separators. The sample report stayed byte-identical across this change.
Both local core copies use all 175 files from the latest suite. The
earlier player confirmations predate the wording changes.

Astra passed the final scoped recheck using the built assemblies.
It verified the hidden-separator cases and the valid XML paths, the
three changed core files, both manifests and the suite evidence.
An authored relative folder name can still contain a blank-looking
character such as U+2800. It is a legal mod-relative path. In free
text the same character before a rooted path triggers redaction.

An intermediate run (`Suite-20261215-112626`) failed. The new warning
fixture also triggered an unused pool warning. A theme now uses that
pool. The first server had written its result before Torch flushed its
job count. The runner now waits up to five seconds for each final log
summary within the existing timeout. The checker still requires one
zero job count per session.

The Torch suite uses a presentation sink. Its forced stops exercise
log retention. Unit tests cover disposal and storage failures.

**Dedicated player check.** Hendrik approved the exact `Reports-05`
package. On 2026-12-15 at 11:44 local time the publisher updated only
the existing Unlisted [core test item](https://steamcommunity.com/sharedfiles/filedetails/?id=3856055120).
It verified the owner, app, ID, visibility and mod tag before and
after submission. The example and probe were unchanged. The SHA-256
of the 175-file core manifest is
`874DB9DC4734CAEEDB0F92BFDF7EFF68AA5556AEEBA3CD14F8F74141D14AD6FA`.
The disposable `SY11 Reports` world used the player server on
`127.0.0.1:27017`. Its download finished at 11:44:40 and matched
175/175 core and 21/21 example files. The server reported no content
errors or warnings at 11:44:48. See `update-Reports-114413.txt`,
`verify-Reports-114414.txt` and `Reports-05-01-Server-hashes.txt`.

The first connection stopped at a password prompt. The temporary
server configuration now uses no password on loopback. After restart,
the active UDP endpoint was `127.0.0.1:27017`. The server recorded the
connection at 11:51:24. Steam completed the client download at 11:51:30.
The client loaded `3856055120.sbm_Scrapyard` at 11:51:34. Both sides
matched all 175 core and 21 example files. See the `Reports-05-02`
hashes and client events under the evidence root.

Hendrik received the visitor refusal at 11:51:57. The autosaved
test world no longer contained the template's promotion after the
password restart. The temporary server configuration had an empty
admin list. After disconnect, the connecting Steam ID was matched
to the template's sole admin and added to that temporary list.
The original configuration stayed backed up outside the repository.
The installed `MyConfigDedicatedData` serializes each administrator as
`unsignedLong`. After restart the stock client connected at 11:53:56
and the server accepted `/sy director` at 11:54:20. This checks a
visitor refusal and admin access after restart. Promotion within
the same running session was not observed here. It [passed](#phase-11-closing)
in Task 16.

Hendrik confirmed successful stock-client pastes of all 32 settings,
the diagnostics and the complete Farm theme on the dedicated server.
The server accepted `/sy debug on` at 11:55:30 and
`/sy settings reset Logging.Debug` at 11:55:37. The backup retained
`true`. The active file had no debug or signal override and no pending
file remained. See `Reports-05-03-events.txt` and
`Reports-05-03-settings.txt`. After the disconnect at 11:56:48 the
player server was stopped. Both Torch servers were down and the
original dedicated configuration matched the backup byte for byte.
The retained world logs were generations 2 and 3. Generation 3
contained both debug commands. The Unlisted core retains the tested
build. Neither the example nor the probe was uploaded.

Astra checked the player evidence against the recorded runs,
package hashes, server events and Hendrik's paste confirmations.

**Remaining observations.** The updated issue wording was checked
with the formatter and fixtures. The following stock-client cases
remain unconfirmed in the [player checklist](plans/2026-12-15-phase-11-task-6-diagnostics-and-logging.md#6-verification-and-delivery).

- Paste the revised issue text, `/sy content`, a structure and a pool.
  Verify known clipboard contents after joining, invalid pages, lookup
  failures, key operations and status checks. Exercise clipboard
  failure and explicit retry, plus normal and minimal HUD.
- Check notice behaviour with signals on and off, through renewals and
  switches and on a fresh connection. Compare a live placement to its trace.
- Check simultaneous admins. Repeat refusal across reconnect and
  promotion during play [passed](#phase-11-closing) in Task 16.

Task 16 also covered the pastes of the issue text, `/sy content`, a
structure and a pool, and the notice on fresh connections with signals on
and off. Clipboard failure and the comparison of a placement with its
trace are still open.

### Phase 11 Task 4 chat settings

The [approved plan](plans/2026-12-14-phase-11-task-4-chat-settings.md)
is in `3ce1274`. Chat uses the same admin check and ticket as the other
commands. The seventh command definition has three forms. The parser
matrix now checks 40 inputs and the catalogue has 26 examples.
Private help uses 12 rows and 452 UTF-8 bytes before the ticket.

- `/sy settings [group] [page]` lists six keys per page. A full key
  takes priority over interpreting a number as a page.
- `/sy settings <key> [value]` reads the value or saves an explicit
  override. Use lowercase `true` and `false`. Names ignore case in chat.
- `/sy settings reset <key>` removes the override. A typed no-op checks
  the current file, leaving its exact number spelling and bytes alone.

**Saved and running values.** `SettingsService` serializes edits on the
game thread. Only the server or host opens storage. The service keeps
the startup resolution, a separate active copy and the last verified
file. Reads need no I/O. Candidate XML goes through the same reader as
startup. Any error or invalid pair blocks even unrelated writes and
resets. A warning alone allows edits.

Of 34 keys, 27 apply at the next world load. The four signal ranges
and durations update together after verification and are read on the
next scheduled scan. Increasing discovery range can mark sites
permanently visited even with both switches off. A saved write or reset
of `Director.Enabled` supersedes a temporary switch, including on a
no-op. A missing director stays unavailable. An activation mismatch
leaves the saved choice intact and a retry checks the switch again.
`Signals.Enabled` and `Logging.Debug` are read-only in chat until
Tasks 5 and 6. The catalogue's `ChatWritable` flag controls the XML
instructions and the chat restriction. New templates say to edit
these two keys while stopped. Existing comments stay as written.

**XML and recovery.** `SettingsEditor` uses source spans from
`WorldSettingsReader` and checks unrelated inputs and sources after
the change. An active scalar keeps surrounding whitespace. A single
generated slot can be reused. Reset keeps a slot already beside an
active element and removes only that element. Appended fields use
the same documentation renderer. The byte limit includes the BOM.

`SettingsStore` compares the accepted bytes before preparation and
again before opening the main writer. It first writes and verifies
the old XML in `.bak` and the proposed XML in `.pending`. Exact main
readback commits even after a reported writer error. A verified
commit survives a cleanup failure, which blocks further edits until
restart. The API truncates on open and offers no atomic replace.
A concurrent external writer can still race the final check.
If writing the backup fails, the main file is untouched but `.bak`
can be incomplete. Never assume a backup is usable without checking it.
A read failure or missing file now gets a different reply from a
successful read whose bytes have changed.

At startup a complete main document wins, including a manual
replacement. Recovery requires two valid side files and a present,
incomplete main that is an exact byte prefix of either. A missing
file never qualifies. For unresolved damage, stop the world, keep
copies of all three files, restore or repair the main XML, remove
`.pending` and restart. Remove both main and pending while stopped
to request a fresh template. See the [startup table](plans/2026-12-14-phase-11-task-4-chat-settings.md#restart-after-interruption).

**Verification.** Unit tests inject storage faults, stale reads and
interrupted snapshots, including a split UTF-8 character, trailing
markup, cleanup failure and interrupted rollback. A supplied roster
and two simulated clients exercise the real scan, delivery and pulse
clock with rapid edits. A client registering between edits receives
the final values at the next scan. Those faults and clients are
simulated. The Torch run did not interrupt a physical write.

The offline Torch suite used the game's binary world storage.
`settings-first` checked the pristine template, changed and reset the
real director, then cleared a temporary switch with a no-op reset.
It saved clearance 321 and sample budget 497 while the running checks
kept 300 and 500. Setting minimum player distance to 2400 then resetting
it left that override only in the backup. `commands-spawn` checked
guarded requests using supplied admin predicates and the same service.
Its existing `DirectorForms` check also exercised the temporary
switches on a test server with no director. The dedicated sender-zero
refusal remained in `signal-session`.

`settings-second` checked the retained XML and backup, both world
sources, the live 321 and 497 and built-in minimum distance 2500.
A separate BOM fixture with an Épave comment went from 497 to 498,
back to a commented 500 and then to 497. Each step compared exact
bytes. The runner verified unchanged main and backup hashes across
starts, the original fixture hash and absence of pending files.

Fable 5.2 found no blockers in the first run (`Suite-20261214-220810`).
After review, the director row states when edits apply, the template
and storage messages above were corrected and four regression cases
were added. Reset beside a retained example deliberately leaves all
surrounding whitespace intact.

Final evidence in `SY-Phase11-Work\Task4\Suite-20261214-222339` includes
`output.txt`, `ScrapyardTestResults.txt`, `Keen-excerpts.txt`, `Help.txt`,
`Command-counts.txt`, the four XML files and their hashes.
Run `2026-12-14T21:27:23.6014205Z`
on 01_211_019 passed 3224 unit tests and 41 Torch cases (35 + 6).
The build had zero warnings and errors. The log shows creation with
zero overrides at 22:24:15 local and two overrides on restart.
The first-scan entries were at 22:24:40 and 22:27:23. All 159 core
runtime files matched the pre-run manifest after the run. Torch stopped.

No Workshop update or stock-client run. Task 5 covers connected
signal switching. The real non-admin connection [passed](#phase-11-closing)
in Task 16.

### Phase 11 Task 3b command metadata

The [Task 3b plan](plans/2026-12-14-phase-11-task-3b-command-metadata.md)
is in `81d4e8e`. The core's `Engine/Commands/CommandCatalogue.cs` and
`CommandDefinition.cs` bring the runtime package to 156 files.
`CommandCatalogue.Default.All` exposes the six definitions in the
order used for unknown-command suggestions. Help ranks place repeat
before clusters. Both the client and the server use the same lookup
for commands and unquoted options. The server still checks permissions
before decoding. The existing readers handle quoting, numbers and GPS.
An unquoted `at` can start a GPS token before command lookup.

Each definition records its admin requirement, purpose, effects,
argument groups, types, defaults and examples. A group with a default
is optional. Choices within a group are exclusive. Both spawn commands
accept seed and placement in either order. The shared placement
argument accepts coordinates or one GPS entry. Metadata is available
for the Phase 13 wiki generator. No command examples run on startup.

**Generated private help.** The heading includes both help forms.
The five other synopses and three shared hints use eight more rows.
The body stays at 372 UTF-8 bytes before the ticket and separator.

```text
Commands (/sy [help])
/sy theme <id> [seed <n>] [here | at <place>]
/sy structure <id> [seed <n>] [here | at <place>]
/sy repeat <cluster id> [here | at <place>]
/sy clusters [within <metres>] (default 10000 m)
/sy director [on | off] (until restart)
Spawn ahead. Repeat defaults to original site.
Quote IDs with spaces. Mod/Id for duplicates.
Place = x y z or pasted GPS.
```

**Compatibility.** The unit tests expand optional groups, alternatives
and orderings into 33 distinct forms. They check every parsed field
for those forms and all 19 documented examples, reject foreign
options, and verify that changing names in a separate catalogue
changes both lookup and help. The reference tests build a fresh
catalogue under each culture, en-US and de-DE. The in-game
`commands-spawn` case checks all nine rows for both help requests
through the session's server and keeps the ticket and promotion checks.

The scratch harness `SY-Phase11-Work\Task3b\ParserCheck.cs` compared
the parser at `efd148c` with the new build on the same 63876 inputs.
The two binary results match byte for byte, including 2248 successes,
61625 syntax errors and three unrelated inputs. Each result includes
the input, acceptance flag and error text. Successful parses also
include the kind and every parsed argument. This is a fixed corpus,
including repeated inputs, plus deterministic randomized combinations.

**Independent review.** Fable 5.2 found no blockers in the first
run (`Suite-20261214-205610`) and reported identical parsed fields
and errors on a separate corpus of 603411 inputs. The follow-up
changes strengthened the field, culture and hint assertions and
made the case-insensitive prefix explicit in the metadata.

**Final suite, 2026-12-14.** Evidence under
`SY-Phase11-Work\Task3b\Suite-20261214-210456`.
Build clean, 3106 unit tests and 41 Torch cases (35 + 6) passed on
01_211_019. Run `2026-12-14T20:08:49.4617665Z`. The two first scans
were at 21:05:58.3788 and 21:08:49.4567 local. The help logged at
21:07:46.5542 matched the approved body exactly after joining the log
rows with LF. The dev server loads the checkout through a junction.
All 156 runtime files matched the pre-run `Core.sha256` after the run.
The final parser comparison matched the original baseline again.
Torch stopped after the run.

No Workshop update or stock-client session. The new heading and
hint wording were verified on the server. Their screen rendering
remains unobserved. Task 6 still owns the shorter director status
and the separate `/sy diagnostics` report.

### Phase 11 Task 3a compact chat

[Plan](plans/2026-12-14-phase-11-task-3a-compact-chat.md) in `c1c14f3`.
`CommandWire.SendLines` groups one answer at a time. The body budget
is 1983 UTF-8 bytes including separators. Whole rows fill the buffer
first. Continuations gain a short topic only if several rows fit and
the heading displaces none. A single oversized row keeps its own
ellipsis. Host and remote use the same bodies. Help now takes 372
bytes with its heading, down from 993 bytes before sender labels.

`CommandChat` suppresses a command before sending. A failed send
restores the previous pending flag and shows one local error unless
an answer already arrived synchronously. A matching session ticket
still accepts delayed replies. The pending flag only admits the exact
unticketed refusal. The server refuses once per sender for the whole
session. Rejoining that server after a refusal can therefore be silent.
A newly promoted admin gets the next answer immediately.

**Automated checks, 2026-12-14.** Evidence under
`SY-Phase11-Work\Task3a\Suite-20261214-200911`. Build clean, 3078 unit
tests and 41 Torch cases (35 + 6) passed on 01_211_019. Run
`2026-12-14T19:12:48.2128798Z`. First scans at 20:10:07.8725 and
20:12:48.2028 local. The 20 new unit cases cover grouping, byte
boundaries, surrogate pairs, reentrant callbacks, sender, input and
ticket checks and failure handling. `commands-spawn` checks message
counts, a 1983-byte answer, a second ticket during a pending spawn,
late failure and refusal followed by promotion. `loot-filled` finds
the requested cluster inside grouped messages. The real dedicated
sender-zero check remains in `signal-session`.

**Stock packages.** The offline world `SY11 Chat Local` and loopback
server `SY11 Chat` use the same 154 core and 21 example runtime files.
`Chat-01\ScrapyardCore.sha256` hashes to
`06B77EC9482C179CE1D667D39EF4475B5ACC663829472761E82DC12A21EE8160`.
Before updating Unlisted test core `3856055120`, the prior server
download matched the 144-file Phase 10 default package. Hendrik
approved the update and specified that the test items keep the
tested versions. Example `3856055153` and probe `3855806580` were
unchanged. The loopback server downloaded the new package and its
files matched. Signals remain off by default.

**Local play.** The stock client loaded `SY11ChatCore_Scrapyard`,
started both roles and registered with signals off. The host audited
help, director status, director off, the seeded Farm and the cluster
list. The parser returns syntax errors before writing an audit entry.
Hendrik reported that the chat layout looked right and confirmed the
seed and coordinates came first, one completion followed and the
cluster totals preceded the rows. He exited without saving. He flagged
the theme count label `themes, landed of picked` as unclear. It counts
director placements that added their anchor against selections this
session, including selections still in flight. Manual spawns are excluded.

**Remote play.** The stock client and dedicated server matched
`Chat-01` (154/154) and the example (21/21). The client registered
with signals off. Hendrik confirmed the layout, progress before one
completion, cluster totals first and both timestamp modes on both
paths. Each command audit contains one help and one status request.
Timestamp appearance, chat layout and absence of an echo are player
observations. The checks did not separately capture wrapping or
scrolling, or repeat every command under each timestamp setting.

The two ordinary global messages appeared at 20:21:18.0213 and
20:21:41.8161. Both the chat log and the Torch chat logger show zero
intervening chat lines. The separate Keen audit records help at
20:21:22.8544 and status at 20:21:33.2323. This checks suppression
without a second player. Recipient isolation and later promotion
were tested in code. After disconnect at 20:23:17 the player server
stopped and its configuration matched the original byte for byte.
The core was verified Unlisted again.

**Malformed input.** Hendrik confirmed that `/sy director maybe`
gave a private error without echo locally and between the remote
chat controls. The unit test covers suppression. The command audit
skips invalid syntax, so the timing comes from Hendrik's report.

**Remaining play checks.** Hendrik joined as an admin. A real
non-admin receiving the first refusal, trying again after rejoining
the same server and gaining admin rights during play were left to Task 16,
where they [passed](#phase-11-closing).
The dedicated sender-zero case and simulated permission changes cover
the server rules. Unit tests cover the pending request flag and
`Could not send command.` after a failed send. No send failure was
observed in play.

**Label correction.** After the stock check, the theme count label
became `Themes (spawns/attempts)`. The 26-byte prefix preserves the
existing packing boundaries. Only `DirectorStatus.cs` differs between
the two runtime manifests. The Workshop item and client downloads
remain on `Chat-01`. Hendrik reviewed the revised wording as a text
example and found it clearer. Only automated tests exercised the new
label in the build.
`Chat-02\ScrapyardCore.sha256` hashes to
`4ED89A0E617816EF7418BDB94BFC4A5AB993F6257CC60BFF6DF7EA76F821939C`.

**Final suite.** `Suite-20261214-202328` passed with no warnings or
errors, 3078 unit tests and 41 Torch cases (35 + 6). Run
`2026-12-14T19:27:16.4433438Z`. First scans at 20:24:24.8017 and
20:27:16.4393 local. All 154 runtime files matched `Chat-02`.
Both servers were stopped at the final check.

**Independent review.** Fable 5.2 found no blockers. Its scratch run
passed all 3078 unit tests. Across 3000 randomized grouping checks,
rows stayed in order and each body fit the 1983-byte budget.
For full multiline examples see `Command-excerpts.txt` alongside
the timestamped `Keen-excerpts.txt` in each suite folder.

### Phase 11 Task 2 settings and value sources

The [Task 2 plan](plans/2026-12-14-phase-11-task-2-settings.md) is in
`215ca4f`. All world settings, 34 today, belong to admins. The pure
[settings code](../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Settings)
works on supplied text. Task 3 will read and create the world file and
pass the resolved settings to consumers. Task 4 adds verified chat edits.
Through Task 2, the session still constructs the original defaults.

- `SettingsCatalogue` describes each setting and binds it to a typed
  field. `SettingsTemplate.Render()` produces six groups and a description
  plus commented example for each key. `Active` and `Example` render
  individual elements. Keep later help and documentation on the same
  metadata. The XML examples describe the planned chat application times.
- `WorldSettingsReader.Read` takes the original text and a deserializer
  for the root-only `SettingsRoot`. Pass null text only if the file is
  absent. An empty file may be an interrupted write. Only `Missing`
  permits first-use generation. Check `CanWrite` before editing, preserve
  the original text and report `Log`. The reader rejects DTDs before the
  serializer and checks the whole document independently for structure.
  The serializer validates XML. The scan supplies the actual values.
- `SettingsResolution` separates supplied scalar text, selected values
  and their origins. An explicit default still comes from the admin.
  Spawn bounds and signal durations each fall back as a pair on load.
  Unrelated valid overrides survive. For chat, reject a proposed edit
  or reset that would force fallback instead of silently changing its partner.
- A manifest `Settings` block now gets an admin-only error. The loader
  skips that subtree and retains valid sibling definitions. The
  complete fixture lost the placeholder, its warning and the warning
  count. Its resolved definitions did not change.
- `ValueResolver` captures the selected origin of inheritable fields
  on structures, themes and slots, including profile and extension
  locations. Use `LootOriginFor` with the same piece, anchor and theme
  as `LootFor`. Explicit empty loot still suppresses fallback.

**Verification, 2026-12-14.** Fable 5.2 approved the initial result
(`Suite-20261214-175803`, 3013 unit tests and 38 Torch cases) with no
blockers. After review, the float check uses the catalogue bounds
before and after conversion. Pair warnings give a remedy, input
diagnostics escape embedded line breaks and the template uses
the singular unit for one job. Four more tests cover the rendering,
timeout limit, multiline input and preserving a manifest's Defaults.

Final evidence under `SY-Phase11-Work\Task2\Suite-20261214-180909`.
The build had zero warnings and errors. All 3017 unit tests passed
(2916 before Task 2).
The two offline Torch starts on game 01_211_019 passed 33 and 5 cases,
run `2026-12-14T17:13:10.3959154Z`. The in-game runs exercised loading
the core and existing cases. World-file behaviour was tested with
supplied XML in the unit suite. The evidence folder also holds the
rendered `ScrapyardSettings.xml` with zero active overrides and
`Check-Format.ps1`, which round-tripped 20000 generated double values
for TravelSeen on .NET Framework with no mismatches.

### Phase 11 Task 1 probe

The [standalone probe](../tests/probes/ScrapyardAuthoringProbe) is for a
disposable world. It is separate from the core, the [signal probe](../tests/probes/ScrapyardSignalProbe) and
the normal Torch test world. The [project](../projects/ScrapyardAuthoringProbe/ScrapyardAuthoringProbe.csproj)
builds the same C# 6 code with the mod whitelist analyzer.

**Offline Torch, 2026-12-14.** Two starts of an offline copy of the
suite world with just the probe and the existing test host plugin,
game 01_211_019. Evidence under
`SY-Phase11-Work\Task1\Smoke-E` includes the two Keen logs and a
manifest. The server config was restored byte for byte. The local
copy and server copy matched all five files.

- At 14:26:50.0254, `LoadData` wrote a template, activated one
  commented element, verified the backup including a non-ASCII
  comment and left a deliberately incomplete main file. At
  14:27:02.8338 the next `LoadData` recovered the backup, reset the
  element and checked exact text equality. This used a fixed test
  string, with no production file parser or general text editor.
- Both starts resolved the physical item and hand item in both
  directions, with empty primary and secondary action lists and no
  blueprint found by result id. An earlier build referenced the
  vanilla datapad icon. The client had it but the dedicated install
  lacked the texture and reported a mod error. The probe now ships
  its own icon and references the game's datapad model.
- The dedicated run had no human player.
  `SY11 Authoring Local` is a fresh offline creative Earth Planet
  copy with autosave disabled. Use `/sy11 tool` to request the item.
  Reload cycles tools, right-click cycles modes and left-click runs
  a diagnostic scan. These are input tests. The named modes do not
  yet implement their final actions. `/sy11 scan` runs the same
  local scan without the item. `/sy11 copy` replaces the clipboard
  with a short, fixed three-line test only when explicitly requested.

**First local check.** Hendrik confirmed the grant, equipping from
toolbar search, both mouse buttons and the diagnostic block outline.
The client logged the same Measure / Export choice after putting the
item away and re-equipping. Reload did not switch tools. The item was
missing from Character Tools. The datapad and hand pose looked wrong.
Replace the placeholder pose before accepting the real tool. The block
outline tests selection for Loot and Processing. Measure needs the
whole piece drawing described in Task 10.

**Second build, Smoke-F.** The character disables the Reload game
action for this inert item. The probe now reads its assigned keys
and mouse button without changing the controls. The game merges
categories by name with `ItemIds.UnionWith`. Extend both Character
Tools and Character Items. Four offline starts found both the probe
and the stock welder in both categories, with no recipe for the probe.

The first two starts repeated the storage test. The third loaded a
different folder (`SY11ProbeFCopy`) with session name `SY11ProbeF` and
found the reset template in the original folder. Changing only the
session name to `SY11ProbeFRenamed` gave a fresh file under that name.
This tests the storage path after a rename. See GroundH below for
Save As and Final-J for a backup restore. Earlier Phase 10 logs show script
assemblies `3856055120.sbm_Scrapyard` on Workshop and
`SY7CameraCore_Scrapyard` for the local test copy. The different
storage folders follow from the assembly names. No settings have
been written by those builds.

**Local check of Smoke-F.** Hendrik found the tool under Character
Tools, confirmed both controls and reported that creative mode let
him equip without an inventory grant. This matches the toolbar's
creative-mode check. The client logged the R binding, all four tools
and re-equips in Loot / Preview and Loot / Overlaps. Hendrik confirmed
that the three lines from `/sy11 copy` pasted exactly, including the
accented characters. The hand pose is still a placeholder.

**Visibility experiment, Smoke-G.** Both category browsing and
name search go through `MyGuiScreenToolbarConfigBase.AddToolsAndAnimations`.
Its physical item filter rejects a non-public definition, then checks
inventory and creative mode for whether the entry is enabled. It
has no admin check. The probe now defaults to hidden and changes
only its own physical item's `Public` flag on the local client
according to the current player's admin status. Reopen G to rebuild
the list. This does not revoke a toolbar shortcut or remove items
already in an inventory. Check permissions independently on every
server action.

Two starts on the offline server saw the same definition object in
the lookup and toolbar list, initially non-public. The local host
can use `/sy11 hide` and `/sy11 restore` to test the menu without
changing permissions. Hendrik confirmed that both the category and
search hid the item and that restoring admin visibility brought it
back. That check left the actual permission level unchanged.

**Non-admin dedicated check, 2026-12-14.** The disposable creative
`SY11 Visitor` server ran on loopback with no configured admins or
promoted users. The original three signal probe files and the five
authoring probe files on Unlisted test item `3855806580` matched both
downloads. At 14:47:34.853 the stock client logged
`local admin=False visitor preview=False toolbar public=False`.
Hendrik confirmed that Character Tools and a search for `SY Authoring`
both omitted the tool while the welder remained visible. He disconnected
and the client unloaded at 14:48:07.779. This verifies listing visibility.
Server-side denial of grants and commands, existing shortcuts, permission
changes during play and a remote admin's tool use are separate checks.
See GroundH below for the remote admin run.

The original Unlisted signal probe was restored. A fresh server
download in `SY11 Restore` loaded only the original probe. A Steam
cache refresh on the stock client also restored the three original
files. Both matched all three hashes with no extra files. The
player server configuration matched the original byte for byte and
Torch was stopped. Evidence is under `SY-Phase11-Work\Task1\Visitor`
and the manifests are in `Visibility-G`. The core and example were
unchanged.

The full run `Suite-20261214-143621` on Smoke-F passed 2915 unit tests
and 38 Torch cases (33 + 5), run `2026-12-14T13:39:47.5931626Z`.
The later visibility edit was tested separately in Smoke-G, the
local menu check and the dedicated check above.

**Ground and subgrid checks, 2026-12-14.** The
[offline fixture](../tests/authoring/README.md) runs only in the
disposable ground test copy. Both `Smoke-GroundG` and
`Smoke-GroundH` ran to completion on the dev server. The latter also
installed the test handler on 21340. The following observations are
from `SY-Phase11-Work\Task1\Smoke-GroundH\Keen-1.txt`. Counts agreed
at 120 and 300 ticks after grid creation.

| Target | Terrain contacts | Grid contacts | Result |
| --- | ---: | ---: | --- |
| Airborne plate | 0 | 0 | uncertain |
| Resting plate | 7 | 0 | ground |
| Plate on a 0.5 m floor | 0 | 16 | fixed |
| Plate on a slope rising 0.395 m over 4 m | 16 | 0 | ground |
| Cart on a 0.5 m floor | 0 | 6 | fixed |
| Cart on bare terrain | 6 | 0 | ground |
| Plate across a half floor | 8 | 8 | uncertain |

Both wheel rays hit an actual wheel block and returned the same
seven-grid mechanical group and support as the corresponding chassis.
The floor cases also saw terrain behind the floor on every grid
contact. Selecting the nearest external surface kept that terrain
out of the result. A wheel has multiple occupied cells. The grid
origin missed the wheel in the first test, and the collision surface
can lie outside those cells. Aim the test ray at the centre of its
occupied cells. When the hit cell is empty, the probe accepts a
single block spanning the grid's entire bounds.

The probe tries up to eight wheel centres and one low block per
cell of a 4 by 4 horizontal grid, skipping duplicate columns. An
upward ray locates the actual underside, then a downward ray skips
the whole mechanical group. It allows a 0.10 m gap and needs at
least two consistent contacts. Terrain often measured about 0.05 m
from the collision surface. These are starting values for Task 8.
Sparse sampling can miss narrow or uneven supports. The live box
uses the longest grid diagonal for its reference axes and does not
apply content overrides. The production piece frame is still Task 7.

**Limits for Task 8.** In GroundH, GroundI and GroupCheck the resting
plate had seven terrain contacts and nine `clear` samples out of
sixteen. Those nine rays found no external surface before ending
0.6 m below the underside. The site rose 0.148 m over 4 m near
the planet's positive X axis. The cause remains unknown. Missing
terrain on a mixed site could leave only grid contacts. The half-floor
test reached 85 mm on terrain. Five samples on the local deck were
just outside tolerance at −102 to −114 mm.

The probe takes the nearest external hit from above the block before
checking its gap. The early station scans included terrain more than
2 m above the underside. Such a hit can obscure the actual support
on a dynamic piece. Recheck hit order, tolerance and the contact
minimum together. The single-block wheel fallback also leaves exact
block selection on multi-block subgrids unproven.

**Local host, GroundH.** In `SY11 Ground Local` Hendrik confirmed
that selecting the wheel and chassis gave the same seven-grid box
and fixed support on the platform. Selecting a wheel on the bare
cart gave ground support. The client log identifies real wheel and
suspension blocks and records six floor contacts for the first cart,
six terrain contacts for the second. The diagnostic drawing expires
after 600 simulation ticks. The production parent selection in
Task 10 will persist.

Channel 21340 in this probe tests the registration, switch, targeting
and report paths. It has no production effect. In single player the
handler replied synchronously, including the initial admin test notice
with the switch off. The log shows on at 15:10:54.094, off at
15:10:57.610 and two verified report parts at 15:11:00.484.
The first 2048 payload bytes end with the first byte of `É`. The
client verifies all 4133 bytes before passing the decoded text to
the clipboard. This tests a known payload, not the general report
format. Hendrik confirmed the switch sequence and the pasted text,
including the split character, accented line and end marker. See
`Smoke-GroundH/client-excerpts.txt`.

**Save As.** Hendrik saved `SY11 Ground Local` as `SY11 Ground Copy`
from the game. The original retained both probe files under
`Storage\SY11GroundProbe_ScrapyardAuthoringProbe`. The copy and
its two backups had the checkpoint files but no Storage folder
(`Smoke-GroundH/SaveAs.csv`). The backups were of the copy, which
already lacked the files. In the installed game,
`MyGuiScreenLoadSandbox.CopyBackupUpALevel` copies top-level files
back. A checkpoint restore can therefore leave newer settings in
place. Back up and restore world settings separately.

**Dedicated admin, GroundH.** On 2026-12-14 the loopback server
`SY11 Admin` loaded a disposable copy of the saved carts. The ten
files on Unlisted probe `3855806580` matched both downloads. The
world, fixture and Rail prefab stayed out of the upload. The probe
wrote to `Storage\3855806580.sbm_ScrapyardAuthoringProbe` on the
server. Evidence is under `SY-Phase11-Work\Task1\AdminRun` with
the two manifests in `Ground-H`. Times below are local.

- The stock client initially saw no admin access at 15:15:21.313.
  At .375 it recognised the admin and made the tool public. At
  .399 it received the switch-off notice. Wait for the local player
  and recheck permissions after joining. The probe sends a fresh
  hello every 120 ticks until a reply, then every 1800 ticks. This
  run did not simulate a missing roster entry.
- The client logged the grant at 15:15:36 and Measure / From at
  15:15:45. The server recognised the equipped tool on both wheel
  hits. At 15:16:19 the deck cart had six grid contacts above
  terrain. At 15:16:29 the bare cart had six terrain contacts.
  Both had seven grids. Hendrik confirmed fixed and ground. Creative
  equip alone cannot establish inventory replication.
- The client received on at 15:17:02.455 and off at 15:17:05.622,
  then verified two parts totalling 4133 bytes at 15:17:08.563.
  Hendrik confirmed the byte count and intact paste, including
  `É`, `Bergung ÄÖÜ – Épave` and `SY11 end`.
- Hendrik ran the spectator and third-person checks. The server
  hit EarthEasyStation armour at 15:17:51 and on subsequent scans.
  All 16 samples together found only one terrain contact on one
  grid. Hendrik saw `uncertain`, as expected with fewer than two
  contacts. At 15:24:17 the server hit a wheel on the deck cart
  and returned fixed again. The request sends camera position and
  forward direction. It does not identify the view mode. No separate
  cockpit or ship-camera result was recorded. The station was close
  enough that this did not prove targeting outside replication range.

After the client unloaded at 15:24:48 the original three files were
restored to the same Unlisted item. The fresh `SY11 Revert` download
loaded the original signal probe at 15:26:25 and reached game ready.
Both downloads matched all three original hashes with no extra files.
The server config matched the original byte for byte and Torch was
stopped. The core and example were unchanged.

**Static pieces, GroundI.** The one-contact station result above led
Hendrik to point out that fixed placement is already invalid for any
child with a static grid. See design §4 and Task 8. The revised probe
checks `IMyCubeGrid.IsStatic` across the mechanical group. It retains
the selection box, checks gravity and returns ground with a static-grid
explanation without sampling the underside. For dynamic children the
contact test is unchanged. This choice says how to place a piece. It
does not prove terrain contact at its current position.

In `Smoke-GroundI` the eight targets and both wheel rays passed at
120 and 300 ticks. Selecting the static deck gave ground with zero
samples. Its separate cart gave fixed with six floor contacts. In
`StationCheck/Smoke-StationI` a disposable offline world loaded the
saved sector from `SY11 Admin`. At 15:29:32 the server surveyed
`EarthEasyStation` directly and returned ground for one static grid
with zero samples. A separate fixture in `GroupCheck/Smoke-GroundGroupI`
anchored a static chassis with six dynamic wheel grids. Selecting a
wheel resolved all seven grids and gave ground with zero samples at
both 120 and 300 ticks. These were offline server checks. The new
rule was not uploaded to the Workshop or exercised by a stock client.

The regression runs for GroundH (`Suite-20261214-150645`, run
`2026-12-14T14:10:10.5717317Z`) and GroundI (`Suite-20261214-152951`,
run `2026-12-14T14:33:25.5678393Z`) each passed the build with zero
warnings and errors, all 2915 unit tests and 38 Torch cases (33 + 5).
The fixtures run in separate worlds outside those counts.

**Backup restore, Final-J.** On 2026-12-14 I invoked the installed
game's `MyGuiScreenLoadSandbox.CopyBackupUpALevel` on a disposable
copy outside the saves directory. The two game backups were from
`SY11 Ground Copy`. I put the later checkpoint (15:11:52) at the
top level, added the two probe storage files under it and restored
the 15:11:48 backup. The checkpoint hash changed. All eleven files
matched the older backup. Both files in Storage kept their previous
hashes. This exercised the actual local restore method without the
menu, cloud sync or a subsequent world load. See
`SY-Phase11-Work\Task1\Final-J\BackupEvidence.txt`.

**Retry check, Final-J.** The test probe now schedules a retry
120 ticks after a hello attempt and replaces that deadline with
1800 ticks from receipt of a valid reply. Set the first deadline
before sending so an inline reply wins. The unit test
`ProbeHelloRestoresDeliveryAfterRosterGapAndLostRefresh` uses that
schedule with the Phase 10 server. One missing roster sample
removed the registration. The first renewal was dropped. A retry
120 ticks later with a fresh key got an acknowledgement and both
markers, including the one added during the gap. This tested the
server and a simulated caller. The Phase 10 client still stops
registering on acknowledgement. Task 5 must address sequence reuse
when a peer is recreated. A receiver keeping its previous high-water
mark could ignore new sets restarting at sequence one.

**Distant target, Final-J.** The diagnostic `/sy11 far` sends a
fixed ray 30 m above the Earth Planet template's distant
`Platform 9870`, directed down the world Y axis. In an offline copy
of the same sector the server resolved the Stereolith block at
15:53:43. This separates server hit detection from the client
having a replicated copy. Normal scans still use the active camera.
See `Final-J\Smoke-StationJ\Keen-1.txt`.

The Final-J build in `Suite-20261214-155405` passed with zero warnings
and errors, 2916 unit tests and 38 Torch cases over two sessions,
run `2026-12-14T14:57:53.1368008Z`.

**Stock Survival client, Final-J.** The disposable loopback world
`SY11 Survival` used the saved station and both carts. The server
logged Survival. Both downloads of Unlisted test item `3855806580`
matched all eleven staged files. Evidence under `Final-J` uses local
times on 2026-12-14.

- The client recognised admin access at 15:59:29.076 and got the
  switch-off notice at .117. Hendrik confirmed receipt of the item
  and successful equip. The grant checks the server inventory count
  after insertion. The client logged the grant at 15:59:52 and
  Measure / From with Reload bound to R at 16:00:01. The administrator's
  creative-tools setting was not recorded separately.
- At 16:00:12 the server resolved the fixed ray to the Stereolith
  and recognised the equipped tool. The stock client could not
  resolve that grid id locally. It displayed the server result
  (ground, one static grid) with the outside-local-list message,
  which Hendrik confirmed. Keep the text result available when the
  local grid is missing. A live box needs a local entity or geometry
  sent by the server.
- At 16:01:18 the station floor gave ground and the static explanation.
  Hendrik confirmed one action per hold for left-click, right-click
  and Reload, with no unwanted actions during the chat and terminal
  checks. The two Processing hits on station armour requested eight
  and eleven neighbouring boxes. Hendrik confirmed the cyan selection,
  orange neighbours and three coloured axes. This probe considers
  only a 3 × 3 × 3 neighbourhood and draws at most twelve extra
  boxes. It does not apply the processing rules.
- Hendrik reported that switching followed the Reload binding.
  The probe only prints the hint on equip. Both logged equips showed
  R. No changed or unassigned hint was displayed in this run.
  Task 12 checks hint updates while the item stays equipped.
- The client logged a cockpit ray at 16:04:33 and a camera-block
  ray at 16:04:48. Both returned no clear grid within 150 m. Hendrik
  confirmed both views faced the horizon. This checks the two paths
  on a miss. Task 9 still needs a positive hit from each view.
- Re-equipping at 16:05:13 restored Ground / Inspect and showed R
  again. The bare cart gave seven grids and six wheel contacts on
  both ends at 16:05:25. Hendrik could barely see the green marks.
  Task 13 should draw an indicator beside each tyre while retaining
  the exact sample point. Treat the drawing as a feasibility check.

The client unloaded at 16:06:51. The original three files were
restored to Unlisted item `3855806580`. The new `SY11 Restored J`
server registered the original signal probe at 16:07:27. Both the
server and refreshed stock client matched the three original hashes
with no extras. The player server config was restored byte for byte
and no Torch process remained. See `Final-J/restored.txt`,
`Final-J/SY11 Restored J-Keen.txt` and the two manifests. No changes
were published to the core or example.

**Repository layout.** At Hendrik's request, `ff57255` puts both
standalone probes under [tests/probes](../tests/probes). All eleven
files still matched the Final-J manifest. The solution compiled all
nine probe scripts from their new paths. `Suite-20261214-161733`
passed with zero build warnings or errors, 2916 unit tests and
38 Torch cases (33 + 5), run `2026-12-14T15:21:18.0480348Z`.

**SY Authoring Tool, Phase 11 planning.** Checked in the
installed binaries on 2026-12-14. `IMyCharacter.EquippedTool` returns
an entity. `MySessionComponentBase.HandleInput` and `VRage.ModAPI.IMyInput`
expose input handling and new button presses. `IMyGui` exposes chat
entry and cursor visibility. Inventory insertion needs a capacity
check before `IMyInventory.AddItems` and verification afterwards.
See the [Task 1 results](#phase-11-task-1-probe) above for the
stock client's inventory, equipping, input and server identity checks.

The game's `MyControlsSpace.RELOAD` uses `MyStringId.GetOrCompute("RELOAD")`.
The mod input interface exposes `IsNewGameControlPressed` with that
id. `MyVRageInput` checks for blocked controls and looks up the
current binding. `GetGameControl` and `IMyControl.IsControlAssigned`
can help with hints. The game blocked the normal Reload action
with the test item equipped. Reading the assigned keys and mouse
button directly worked in the probe.

**Chat sender and timestamps.** Checked in the installed game code on
2026-12-14. The core uses `SY` for replies and suppresses input
echo. `MyAPIUtilities.ShowMessage` passes the sender and text to
`MyHud.Chat.ShowMessage`. In `MyHudControlChat`, the game reads
`ShowChatTimestamp` once for the whole message list, draws the time
when enabled and appends the sender separator itself. The standard
chat path has no per-message timestamp switch. The built-in
`/timestamp off` and `/timestamp on` commands in `MyChatCommands`
save that player's preference for all chat.

The scripted and coloured paths (`MyVisualScriptLogicProvider.SendChatMessage`
and `SendChatMessageColored`) also reach `MyHudChat.ShowMessage` through
`multiplayer_ScriptedChatMessageReceived`. `IMyUtilities.SendMessage` sends
to global chat in multiplayer and would expose private replies. None
of these paths skips the timestamp. A short multiline reply can use
one local `ShowMessage` call with embedded `\n`. The chat control draws
the timestamp and sender once per item, then `MyRichLabel.Append`
splits the body into lines. `CommandWire.TryUnpack` separates
the ticket at the first newline and preserves later newlines in the
body, so grouping reply lines needs no change to the packet format.

Built in phase 6, task 8: `/sy help`, `/sy theme <id> [seed <n>] [at <x> <y> <z>]` and
`/sy structure <id> [seed <n>] [at <x> <y> <z>]`. Built in phase 7, task 8: `/sy clusters
[within <metres>]` and `/sy repeat <cluster id> [here | at <place>]`, and for the three
commands that take a place, `at <GPS entry>` and `here` (below). Phase 8
added `/sy director [on | off]`. These are the six commands currently
accepted by `AdminCommands.TryParse`. The [measurement tool](#measure-command-design-9)
is still at the design stage.

- **Path of a command.** `CommandClient` exists wherever a player can type (not on a dedicated
  server). It hears every typed line through `MyAPIGateway.Utilities.MessageEntered`, takes
  those that start with `/sy` as a word of their own out of the chat (`sendToOthers = false`),
  and passes the original text to `SendMessageToServer` on 21337.
  `CommandServer.Receive` receives the sender ID. The session returns
  each body with targeted `SendMessageTo` or calls `Show` directly
  for a local player on a host.
- **A message is a ticket, a line break and the text, as UTF-8** (`CommandWire`). The
  ticket is a random number the client makes up for its session; the server sends it back
  with each answer except the fixed refusal. `fromServer` is not
  enough: by the game's code a client's `SendMessageToOthers` is passed on by the server,
  and the other clients' handlers get it with `fromServer` true. So without the ticket a
  changed client could make every other client show any text as the engine's.
- **Who may:** `IMySession.IsUserAdmin(sender)`, asked on the server before anything of the
  message is read. An offline human player with a nonzero id is the
  owner. The dedicated server's local sender zero is refused, as the
  `signal-session` case verified. Whoever is no admin
  gets one line and one line in the server's log, once in a session; after that their
  requests remain silent even across reconnects. A promotion takes
  effect on the next request.
- **When the engine is not running** (its start failed, which the server's log says), the
  server still has its message handler: an admin's command gets the one line `the Scrapyard
  engine is not running in this session; the server's log says why`
  (`ScrapyardSession.NotRunning`), sent back with the message's ticket. Anyone else gets
  nothing. Before the phase 7 review such a command was not answered at all. Run by no
  test: the cases run on a server whose engine started.
- **The handler is registered in the first update,** not in `LoadData`: the game takes
  message handlers only on its update thread.
- **Ids.** `Mod/Id`, or the bare id when one mod has it; case counts. An id nothing has
  gets the content log's error for it when one was written and is not used (a theme whose
  faction is missing), else the list of what there is.
- **A structure alone** (`ClusterRoll.RollStructure`) is the anchor of a cluster without a
  theme, with what its own slots bring. Its grids belong to the faction its mod's
  `Defaults` name as `Owner`; without one the command is refused.
- **Where.** `at`, or ahead of the sender (`SpawnPlace.Ahead`): from
  `IMyPlayer.GetPosition()`, the way the controlled entity faces along the ground, as far
  as the anchor's box reaches from its pivot plus 10 m, so that the anchor stays 10 m away
  whichever way the planner turns it. A theme's other pieces may still come to lie around
  the sender. The sender is what they control (their character, or the cockpit they sit
  in), not their spectator camera, and nothing for a dead player. Decided by Hendrik in
  the try-out: at first the anchor came exactly where he stood, which is no use for
  looking at it. The place must be within
  1000 m over the highest ground of the planet `MyGamePruningStructure.GetClosestPlanet`
  gives. The site is used as given.
- **Replies.** `Farm (ScrapyardExample), seed 110, at <x> <y> <z>` at once, with 17
  digits (`"G17"`; `"R"` does not always give a number back as it was on .NET Framework,
  about one coordinate in 180,000). The callback gives a rejection or
  one summary such as `Cluster #7 spawned (15 of 16 pieces)`. Omission
  counts and the first failure follow on separate rows as applicable.
  Zero additions give no cluster ID.
- **World settings** (`GameSetup.Warnings`, logged as `Scrapyard: warning: …` at load on the
  server): trash removal on, unsupported stations on, `ResetOwnership` on,
  `EnableSelectivePhysicsUpdates` on. `ResetOwnership` works for one load only: by the
  game's code blocks lose their owner while the save is read, and `MySession.LoadWorld`
  then switches the setting off, so nothing spawned afterwards is touched. What the
  engine spawned before that load is.
- **Smaller things.** A line of chat for one player: `MyVisualScriptLogicProvider.
  SendChatMessage(..., playerId)` goes to every client and is filtered there, and its
  `playerId` is an identity id; `ShowNotification` goes to one. The engine sends its own
  message and shows it with `MyAPIGateway.Utilities.ShowMessage` on the client. Built-in
  chat commands are handled before `MessageEntered` is raised. A player for a Steam id:
  `IMyPlayerCollection.TryGetIdentityId`, or `GetPlayers` with a filter.
- **Limits as built.** "Ahead" is measured from the block the admin controls, not from the
  grid it is part of: from the cockpit of a large ship the anchor can come inside that
  ship. An id that contains a double quote can't be typed. The refusal for a non-admin
  comes without a ticket; a client shows it only as the first answer to a command it sent.
  The ticket is two draws of one `Random`, so 32 bits at most, not the 64 its length
  suggests. A message the server can't unpack (over 2000 bytes, no line break) is logged
  and gets no reply; a reply over 2000 bytes is dropped by the client.
- **In-game case `commands-spawn`** runs as sender 0 with `at` and
  supplies its own admin check. The separate player tests exercise
  the chat hook. In an offline world `MySession.GetUserPromoteLevel`
  grants owner to nonzero player ids. The local dedicated sender is zero
  and has no promotion in the test world. Its first real request gets
  `AdminsOnly` without a ticket and repeats are ignored.
- **`/sy clusters [within <metres>]`** (phase 7). The live records of the session's table
  whose centre (`ClusterRecord.Centre`, the ground at the site) lies within the distance of
  the admin (default 10000 m, `ClusterList.DefaultWithin`), nearest first, at most 10, one
  line each. Totals come first, for example `4 live, 1 ended within 10000 m`.
  A row reads `#3: Farm (ScrapyardExample), seed 110, 16 grids, 12 counting, 523 m NE`
  with `, placing` at the end while its job runs. A
  structure spawned alone is named by its structure. `grids` is how many grids the record
  has; `counting` how many of them count by the table's rule (`ClusterTable.Counts(record,
  grid)`: ownable and not claimed, or any grid in a cluster of unownable grids only), so a
  claim shows as one fewer. The distance is the straight line, in whole metres; `n live`
  counts every live record within the distance, also those past the tenth; `m ended` the
  ended entries within it. Extra records get a separate count such
  as `2 more omitted (nearest first)`. The summary gives the requested
  distance in the shortest form that reads back as the
  same number (format `R`): as typed, `10000` or `2.25`, and with an exponent only below
  0.0001 or from 1e15 on (`within 1e-30` gives `within 1E-30 m`, `within 1e308` `within
  1E+308 m`; run in Windows PowerShell, .NET Framework). `within` takes any finite number
  above 0. Records at the same distance are listed in the order of their ids. A live
  record whose centre is not a finite number, which only a hand-edited save gives, is in
  no distance, so it is not in `n live` within it, and is not listed; it is named in a
  warning such as `2 omitted (invalid centre): #4, #7`. The server
  or a test (sender 0) sees totals and every live record in opening
  order. A player without a position sees totals, the first 10 records,
  any omitted count and `No position. Oldest first, no distances.`
  A supplied range adds `Range ignored.` The argument to `within`
  must be a number above 0 in metres; anything else after `clusters` is refused. The lines are made
  in the engine (`ClusterList`, unit-tested) over a copy of `ClusterTable.Live`.
- **The bearing** is one of N, NE, E, SE, S, SW, W, NW: the direction from the admin to the
  cluster's centre along the ground at the admin's place (the offset with its part along
  the admin's up taken out), clockwise from north. Up is away from the centre of the planet
  `MyGamePruningStructure.GetClosestPlanet` gives for the admin's place. The game does not
  turn planets (from the world to a planet's own frame is the shift `MyVoxelCoordSystems.
  WorldPositionToLocalPosition(PositionLeftBottomCorner, …)` alone), so every planet's axis
  is the world's Y. The game shows no compass and names neither pole north.
  - **North is the pole at world -Y, by choice** (phase 7 review): that is where the mod
    HUD Compass (Steam workshop 1469072169), which players read their bearings off, puts
    its N. Read in its `Data/Scripts/Zkillerproxy/Compass/Client.cs`, `Client.Draw`: a
    comment calls `PlanetCenter + (0, AverageRadius, 0)`, the +Y pole, north, but the
    direction it shows as N is `PlayerRelativeNorth = (a × d) × d` with `a` the player to
    that pole and `d` the player to the centre, which is `d (a·d) - a |d|²`: along the
    ground, away from the +Y pole. It turns the player's forward and that direction by
    `CreateRotationFromTwoVectors(up, (0, 1, 0))`, takes `Vector3.GetAzimuthAndElevation`
    of both (azimuth from -Z, growing towards -X), and draws the letters at `Compass =
    (forward - north)/π - 1` plus each letter's offset, N at -1 and E at -0.5: N in the
    middle when the player faces that direction, E in the middle a quarter turn to the
    right of it. So the mod's E is the right of one who faces its N (`Forward × Up`), as
    the list's east is. Read, and replayed in a unit test
    (`TheBearingIsThePointHudCompassShowsAheadOfOneWhoLooksThatWay`, which does the mod's
    arithmetic for four places on two planets and 45 directions along the ground from each,
    and finds the list's point is the letter nearest the middle wherever that letter is
    not near the edge to the next one; over 100 directions are compared). Seen by Hendrik on 2026-12-11 with the list as first built, when
    north was +Y: the list said SE for a cluster the compass showed to the NW; a unit test
    holds that case (`WhatTheListCalledSouthEastHudCompassPutToTheNorthWest`). The bearing
    with north at -Y is not yet seen in the game.
  - What the game itself has: its latitude for material rules is the Y of the direction
    from the centre (`MyPlanetMaterialProvider`: `ps.Latitude = ps.Gravity.Y`, with
    `Gravity` the local position over its length), so it counts towards +Y, the list's
    south. Its longitude (the same `ComputeSurfaceProperties` takes `(-Gravity.X,
    -Gravity.Z)` normalised and gives its second part, or 2 minus it where `Gravity.X` is
    below 0) is 0 at +X, 1 at -Z, 2 at -X and 3 at +Z, where it jumps back to -1. At +X the
    list's east is +Z, so the longitude falls towards the list's east. Read, not run; the
    game shows neither to a player.
  - The engine's own map frame (`MapFrame`) has no north: its forward is
    `CalculatePerpendicularVector(up)`, which is of no use to a player. No bearing is given
    at a pole (where the sine of the angle between up and the axis is below 1e-6, a number
    without a unit: about 6 cm from the pole of a planet of 60 km), with no planet, for a
    centre less than 1 m away along the ground, or for a place or an up that is not a number
    (NaN or infinite); the line then has the distance alone.
- **`/sy repeat <cluster id> [here | at <place>]`** (phase 7) plans the record's theme, or its
  structure when it has no theme, with the record's seed, at the record's `Site` (as it was
  given to the planner) or at the place given, and goes on as `/sy theme` and `/sy
  structure` do: the same owner, the same planet check, the same replies
  (`(NPC-SY) KCLang Truck #03 (ScrapyardExample), seed 5, at <x> <y> <z>`, then `planned …`
  and `spawned …`). The record's keys are full keys (`Mod/Id`), which the lookup takes as
  they are: a theme or structure the content no longer has gets the lookup's own error
  (`there is no structure 'ScrapyardExample/(NPC-SY) KCLang Truck #03'. There are …`).
  For a missing or ended ID, the reply points to `/sy clusters` and
  explains when to [check the world log](Admin-Guide.md). The id
  must be a whole number from 1 up; a seed can't be given (`'seed' is not understood: at
  <x> <y> <z>, at <GPS entry> or here`). A record that names neither theme nor structure, which only a damaged or
  edited save gives (`TableText` reads a cluster line with both key fields empty), gets
  `the record of cluster <n> names no theme and no structure, so it can't be repeated`. A
  record whose site or centre is not a finite number (only a hand-edited save gives one)
  gets `the record of cluster <n> has a site or a centre that is not a finite number, so it
  can't be repeated`, with `here` or `at` too: the planner is never given such a site, and
  the list could not say where the cluster was (phase 7 review; a step of
  `commands-spawn`). At
  the record's own site with the cluster still standing, the new cluster comes into the
  old: that is what was asked for. Run in `commands-spawn`: the truck
  spawned alone with seed 5 is listed as cluster 1 with `1 live, 0 ended`, and its repeat
  about 180 m away has a new record with the same structure and seed and the new site. Both
  trucks are measured in the update after their job ended, at the same age: a loose piece
  settles afterwards (measured against the settled first truck, the wheelbarrow on its
  roof was 0.42 m and 62.6 degrees off on the map). The truck stands on the map of its own
  site where the first stands on its own, 0.0649 to 0.0653 m and under 0.001 degrees off
  over four runs (allowed 0.2 m and 0.1 degrees); the 6.5 cm is the grid's origin, which is
  above the ground, over ground that slopes another way at the other site. Every other
  grid is held against its truck, as on a map a grid high on the truck moves with that
  slope: the wheelbarrow was 0.0001 to 0.0056 m and under 0.001 degrees off (allowed
  0.05 m and 0.1 degrees). A repeat without `at` is planned at the first's site exactly and
  spawned into it. A record without keys gets its line. The case works on a table, a
  tracker and a runner of its own, made again before the truck, since the Farms before it
  leave ended entries; `/sy help` and `/sy clusters` also go through the session's own
  server, which spawns nothing.
- **Run by hand, 2026-12-11** (phase 7, task 8, step 5): Hendrik ran the plan's list in
  single-player with a client and reported it a success in every step: a claim and its
  end, a cut, a paste, a repeat, save and load, Save As, a new world after another in the
  same process, and the first world again. He reported no further detail. Typing
  coordinates for a repeat was found a nuisance, which is where `here` and the GPS entry
  below come from.
- **Run by hand, 2026-12-11, later** (after task 8): Hendrik tried `/sy repeat` with `here`
  and with a GPS entry pasted into the game's chat box, and reported that both work. He
  found the bearing of `/sy clusters` the opposite of what HUD Compass showed; that is
  what moved north to -Y (above). The corrected bearing he has not yet seen.
- **Places that need no typing** (phase 7, task 8, step 7). `/sy theme`, `/sy structure` and
  `/sy repeat` take `here` or `at <place>`, where a place is `<x> <y> <z>` or a GPS entry as
  the game copies it, pasted as it is: `/sy repeat 3 at GPS:My old base:-45123.5:14700.25:
  -2160.125:#FF75C9F1:`. The help says `[here | at <place>]` on each of the three lines and
  `A place is <x> <y> <z>, or a GPS entry as the game copies it, pasted as it is` on its
  last.
  - **The GPS entry as the game writes and reads it** (read, Sandbox.Game.dll). The GPS
    screen's copy button calls `MyGps.ToClipboard`, which writes `MyGps.ConvertToString`:
    `GPS:<name>:<x>:<y>:<z>:<colour>:`, each coordinate `double.ToString(CultureInfo.
    InvariantCulture)` and the colour `ColorDefinitionRGBA.Hex`, `#AARRGGBB` (the default
    `#FF75C9F1`). Its paste button (`MyTerminalGpsController.OnButtonPressedNewFromClipboard`)
    and every chat line from another player (`MyGpsCollection.ParseChat`) go to
    `MyGpsCollection.ScanText`, which takes the matches of `GPS:([^:]{0,32}):([\d\.-]*):
    ([\d\.-]*):([\d\.-]*):(#[A-Fa-f0-9]{6}(?:[A-Fa-f0-9]{2})?):` in the text and, when
    there is none, those of the same without the colour; it parses each coordinate with
    `double.Parse(…, CultureInfo.InvariantCulture)`, rounds it to two decimals and skips a
    match whose numbers don't parse. `ParseOneGPSExtended`, which the GPS screen does not
    use, takes the same with `(.*)` after it and keeps what follows the colour as more
    data. So the game reads an entry as `GPS:` in capitals, a name of
    up to 32 characters without a colon, and three coordinates of digits, points and minus
    signs, each ended by a colon; what follows the z's colon it does not need.
    `MyGps.PositionToPasteAbleGpsFormat` writes `GPS:<name>:<x>:<y>:<z>:` with one decimal,
    for logs. On .NET Framework `ToString` writes 15 significant digits, and a coordinate
    whose size is below 1e-4 (but not 0) or from 1e15 with an exponent (`9.9E-05`, run in
    Windows PowerShell), which the game's pattern does not read back.
  - **As built.** The engine reads that and nothing looser: after `at`, a word that starts
    with `GPS:` is an entry. In one way it is stricter: the entry must begin the word after
    `at`, where the game's pattern is not anchored and finds an entry anywhere in a text
    (`GPS:a:1:2:3:` inside `GPS:GPS:a:1:2:3:`, which the engine refuses). The chat line is
    split into words at white space, so an entry's name with spaces would fall apart: after
    an unquoted `at`, a word that starts with `GPS:` and has a colon within 32 characters
    of it runs to that colon, spaces, tabs and all, and from there to the next white space
    as any word does. An entry in quotes is read too. The coordinates must be digits, points
    and minus signs and parse as the game parses them (`NumberStyles.Float |
    AllowThousands`, invariant); a number too large for a double is refused, as `TryParse`
    on .NET Framework gives false for it (run in Windows PowerShell). They are not rounded:
    the site is the entry's point as written. What follows the z's colon up to the next
    white space (the colour, or more) is part of the entry's word and not read, as the game
    does not read it: text glued to an entry without a space goes with it, so
    `…:#FF75C9F1:seed 5` takes no seed and `…:3:here` is no `here`. Errors, each followed
    by `. /sy help`: `at needs a GPS entry as the game copies it,
    GPS:<name>:<x>:<y>:<z>:, or three numbers.` and then `Its name, after GPS:, runs past
    32 characters or has no colon after it` (the word is not quoted: past 32 characters it
    ends at the name's first space), `'GPS:My Base:1:2:3' ends before the colon after its
    z`, or `Its y, 'two', is no number`. Three numbers that are none: `at needs three
    numbers after it, x, y and z, or a GPS entry as the game copies it:
    GPS:<name>:<x>:<y>:<z>:`; so does `gps:` in small letters, which the game does not read
    either. Elsewhere than after `at`, `GPS:` starts a word like any other.
  - **`here`** is a few metres ahead of the one who typed, placed as `/sy theme` and `/sy
    structure` place a cluster with no place given (`SpawnPlace.Ahead`, above). For those two
    it is what they do anyway; for `/sy repeat <id> here` it is the reason for the word,
    since a repeat without a place is at the record's own site, as before. Without a place
    of the sender's, after the record, the content and the faction were found: a theme or
    a structure, with `here` or without a place, gets `you have no place in the world, so
    the command needs one: at <x> <y> <z> or at <GPS entry>` (the server itself, sender 0,
    or a player not in the world) or `you control nothing in the world, so the command
    needs a place: at <x> <y> <z> or at <GPS entry>`; one text serves both, as the command
    needs a place in either. A repeat with `here` needs no place, so it gets the same first
    half and then `so here has no place for you: give at <x> <y> <z> or at <GPS entry>, or
    no place for the cluster's own site`. `here` and `at` together: `here and
    at are both given: the place is one or the other`; `here` twice: `here is given twice`;
    an id `here` must be quoted, as `seed` and `at` must. Anything else in the place of an
    option: `'<word>' is not understood: seed <number>, at <x> <y> <z>, at <GPS entry> or
    here` (without the seed for a repeat).
  - **Run in `commands-spawn`:** a repeat of the truck at `GPS:Repeat site <n>:<x>:<y>:<z>:
    #FF75C9F1:`, the coordinates written as `MyGps.ConvertToString` writes them, spawns the
    truck again with a new record whose site is the entry's point; `/sy theme Farm here`,
    `/sy structure "(NPC-SY) KCLang Truck #03" seed 5 here` and `/sy repeat <id> here` from
    sender 0 each get their no-place line and bring no grid. `here` with a place, the line
    for one who controls nothing, and a GPS
    entry pasted into the game's chat, are run by no test: the case has no player. Hendrik
    tried `here` and a pasted GPS entry by hand on 2026-12-11; both work (above).

- **`/sy director`, `/sy director on`, `/sy director off`** (phase 8 task 9). The status
  only reads (`DirectorStatus.Lines`): asking makes no record, draws no number and logs
  nothing but the command's own audit line. The switch answers with just `Director on` or `Director off`.
  Without a director (it failed to start) all three answer `the director is not running
  in this session`. A restart restores the world setting.
  - **The lines.** `Director on, 1 in flight` or `Director off`. A
    job: `job 1 for P7, seed 534011718, queued`; with a theme `job 1 for P7,
    Camp (T), seed 534011718, 4 of 24 candidates tried`, `…, spawning`, `…, spawned,
    finishing`, `…, failed, finishing` (the last two for a job its callback has ended and
    the director has not taken out yet). A player: the name, then facts side by side,
    `P7: in a safe zone, 300 of 6000 m from the travel point, first attempt free, attempt
    open, waiting for a placement slot, retry not before 1 s, cooldown 2 s, last: another
    placement is in flight`. Metres are rounded down, seconds up; the retry is a lower
    bound, as the attempt comes at the player's next evaluation after it. A connected
    player without a record: `P7: new to the director, first attempt free`. One who is
    not connected: `50, offline: no travel point, first attempt free`. At most eight
    players: the one who typed, the other connected ones by identity id, then records of
    players who are not connected; then `and <n> more`. `No players`. Themes:
    `Themes (spawns/attempts): Camp (T) 1 of 1, …` in ordinal order, at most 20 lines,
    then `and <n> more themes`, or `No themes tried`. When both are
    empty, combine them as `No players or theme attempts`.
  - **The wire.** A message is 2000 bytes with the 16-character ticket and its separator,
    and a client drops a longer one without a word. So every status line is at most 1900
    bytes of UTF-8, cut at a character (never inside a surrogate pair) with `…`, theme
    lines broken between two themes; control characters, U+2028 and U+2029 become a
    space. The 1900 is the status's own choice of where to break its lines.
  - **Every answer of every command is fitted to the wire** (`4fabfab`, 2026-12-13).
    Before it, an error that repeated a pasted word (`/sy <word>` with 1900 characters:
    2011 bytes with the ticket, `/sy repeat <word>` 2040, nine shapes reproduced) or a
    lookup beside long content names passed the 2000 bytes, and a remote admin got no
    answer. `CommandServer.Run` wraps the reply, so every body, a late one from a
    spawn or a plan too, goes through `CommandWire.Fit(line, CommandWire.MostLineBytes)`:
    the room is `MostBytes` less the ticket (`TicketLength` 16, which `NewTicket` uses)
    less the line break, 1983 bytes; a longer line is cut at a character and ends in
    `…`, so it loses its end, for a lookup the tail of the listed keys. The host is
    shown the same fitted text. The only lines that do not pass there are two short
    fixed ones (admins only; not running). The parser's errors repeat a wrong word cut
    to 40 UTF-16 units (`AdminCommands.Echo`), which changes their text only for a word
    longer than that. **An id of content is repeated whole**, typed or from a record:
    a cut at 200 units was built and taken out again, as two records of `/sy repeat`
    whose keys differ only past it got the same error, and the `…`, two bytes more than
    the character it replaced, could cost a complete answer the end of a listed key.
    The first try, a fit at 1900, cut answers of 1901 to 1983 bytes that had arrived
    whole before. Everything else is byte for byte as before: 3330 answers compared
    with the build before it. Measured in the game with the ticket: `/sy theme` with a
    1900-character id 2000 bytes (2009 unfitted), `/sy structure` with an id of 200 `€`
    and ten keys listed 1073. A ticket that is not the engine's own 16 ASCII characters
    can still pass the limit; the engine's client makes no such ticket. **Shown by no
    test:** an over-long `spawned … : <failure>` line and an over-long line from a
    caught error (both go through the same wrapper; making them long means breaking
    something on purpose).
  - **The game's compiler and a disposed iterator.** A test case that disposed its own
    suspended iterator at clean-up unbalanced the profiler and watchdog counters the
    game injects into script code: every `yield` counts as leaving and entering the
    method, and the disposal counts one more leaving. A case clears the reference and
    does not dispose it.
  - **Read in the game:** `MyAPIGateway.Players.TryGetIdentityId(steamId)` looks the id up
    with serial 0 in a table that also holds players who are not connected, and gives 0
    when it finds none (the server itself). The chat field takes 4096 characters with
    Steam's networking (read, phase 8 review: the field asks the networking service;
    EOS gives 128 and the null service 512). The
    game's rich label breaks a line at LF and CRLF, not at U+2028 or U+2029. Network
    messages and chat are processed before the session's update, so a command does not
    meet the director in the middle of a run; the status reads players and planets
    through the same `GameDirectorWorld` and its lists.
  - **The session** makes the director before the command server, each in its own guard:
    a director that fails leaves the commands, a command server that fails unloads the
    director again.
  - **Run:** `DirectorStatusTests` and `AdminCommandTests` (the lines written out; 88
    mutations over two review rounds, the surviving ones given tests or shown equivalent);
    `commands-spawn` checks the idle status as one multiline answer.
    A counting world shows that status reads the players once, that
    the switch skips that read and that a player with a travel point
    needs one planet lookup.
  - **Run by hand** by Hendrik in single player on 2026-12-13: status, off and on and
    three director spawns (each a Farm, spawned within about a second of the pick) were
    fine. The director then refused with `the area is full (12 of 10)`: two live clusters
    and ten ended ones from earlier sessions of that world, still within the memory of
    ended clusters. That count is of clusters, live and ended, whoever placed them, the
    commands' among them. He set the memory from an hour to ten minutes (*Grid ownership
    and tracking*). The world had trash removal on, which the mod warns about at load.




## Future test harness

The [Torch suite](#running-the-tests) now covers many of the original
questions. The list below records earlier decisions and candidates for
additional checks.
- Joined small grids (attached by rotor and so on to a larger structure) never end up below
  ground at the structure's planned height. The game reacts badly to dynamic grids inside
  terrain.
- Answered in phase 6 (*Planet physics and dynamic grids*): small grids are laid with their
  bottom on the highest ground under them and held until the ground has collision; the rule
  stays automatic. The question as it was asked: Small grids spawn cleanly above ground. Test whether the engine can place small-grid pieces
  (standalone, and joined to a larger structure) at or just above the terrain reliably, without
  elaborate measures (extra terrain sampling, settling tricks). If it can't, the fallback is an
  authored offset that spawns them a little higher, accepting that they drop and land with a
  small crash. Outcome decides whether the design's rule for a fully dynamic piece (§4.2
  *Ground height*: its bottom clears the highest ground under it, with no clearance) stays
  automatic or becomes an authoring value.
- ~~Freeing prefabs after load actually releases memory.~~ It does (*Creating grids*).
- Converted content: a converted prefab stands at the same height and orientation as the old MES
  spawn did (checks the conversion, not the engine).
- ~~Spawn protection prevents settling damage and splits on slopes.~~ Not built; the case
  `example-clusters-stand` fails when a piece loses a block while it settles.
- Dynamic pieces spawned 5–10 km from any player don't sink into the terrain (see *Planet
  physics*). Done in phase 6: they do, and are held until the ground is there.
- Every multi-grid piece in the sample content spawns intact: all rotor and wheel connections
  attached, nothing falling off. Done in phase 6 for the example content (`pieces-stand`,
  `example-clusters-stand`: the harvester's six grids and the bridge's 18 stay one group).

## Measure command (design §9)

### Phase 11 Task 7 relative placement

The [Task 7 plan](plans/2026-12-15-phase-11-task-7-relative-placement.md)
was committed as `37d4521`. The [editor examples](Content-XML.md#pinned-at-a-fixed-spot)
show both frames. `Engine/Authoring` has no session, selection, terrain
query, storage or clipboard access. Task 8 supplies live snapshots.
Task 9 will expose the chat workflow.

**Caller contract.** Construct a `PiecePose` with the resolved measure,
original prefab index and current world matrix of a verified reference.
For a built prefab, map `BuiltPiece.Reference` through `PrefabIndex` on
the result of `PieceBuilder.Build`. The first largest surviving builder wins, including
unknown blocks still present. A removed grid changes the builder indices.
The orientation source may differ. Task 8 must verify identity and
freshness, reject an ambiguous reference and include static requirements
from the full group or definition. `RequiresGround` also covers
`PieceMeasure.HasStatic`. A static parent can carry a dynamic fixed child.

**Frames.** The installed VRage.Math uses row vectors. `PiecePose`
recovers `inverse(ToPiece) * gridWorld` by inverting the rigid rotation
and subtracting the rotated pivot offset. `MeasuredPin.Fixed` takes the
difference between nearby world pivots before rotating to parent axes.
The basis checks reject non-finite, non-affine, reflected, scaled and
skewed transforms outside 1e−5 tolerance. Small drift is corrected with
Up taking precedence as in `PlanJob.Local`. A vertical Forward is legal.
With a known nearest standing ancestor, supply it as the third argument.
After conversion to floats a Forward XZ length just below 0.05 can reach
the threshold where the planner switches axes. The exporter checks the
accumulated turn before and after reload and refuses a material change.
Without that context the guarantee covers the immediate fixed pose.

**Ground.** `MeasuredPin.Ground` needs one map shared by both pieces.
The caller must verify the same body, usable gravity and either radial
projection (supply the planet centre) or parallel verticals (null centre).
`GroundMap.Standing` uses a known level plane and lifts, each
`Bottom − Box.Min.Y`. Undo the lift along each piece's Up before
projecting its ground point and direction along the local vertical
onto the common plane. For a fixed parent, supply the nearest standing
ancestor and that ancestor's lift. Use the accumulated fixed transform
for the parent's map position and `PlanJob.PinnedTurn` for its heading.

`GroundMap.Current` defines a new map on the surface beneath the parent.
It uses the two current pivots. A slope can move a dynamic pivot sideways
when the planner lifts it. The cluster table lacks each piece's lift and
ancestry. Carry the returned `Note` to the author. A missing map, unusable
vertical, projection too close to parallel with the map or ambiguous
ground heading fails. The exporter never chooses support or retries
another mode. Terrain will set height and tilt again and may refuse a site.

**Reader and writer.** Either method returns a placement with complete
XML or a reason with neither. `PinXml` expands exponent notation and
checks the reader's decimal conversion before building XML from the
same tokens. It rejects offset loss above 1 mm per component and checks
direction or turn differences to 1e−5. Fixed output includes both axes.
`DefinitionBuilder.Pinned` also accepts fixed `Yaw` with full XYZ and
neither axis. The loader reuses the prefab's rounded sine and cosine.
Inspection preserves explicitly written yaw, including zero. Ground pins
keep their existing heading and optional height rules.

**Automated checks, 2026-12-15.** The build and both generated schema
checks passed. The two-start suite ran 3,514 unit tests and 43 Torch
cases (37 + 6), with first run `2026-12-15T11:23:05.6757976Z` and final run
`2026-12-15T11:26:18.0478704Z`. Evidence is under
`..\SY-Phase11-Work\Task7\Suite-20261215-122211`. The `pin-export` case
uses Farm seed 110 and the real hangar, truck, both wheelbarrow placements
and dumpster. It builds their reference grids, exports placements and
loads an in-memory copy of the slot XML through the game reader. It
plans again on a plane and the test planet. The measured dumpster
offset differed by 0.635 mm on the planet. The comparison there uses
map spot and heading for the dumpster because terrain is sampled again.
The flat run also compares full standing poses and fixed yaw shorthand.
Both starts reported zero content errors and zero session jobs. The
trash-removal warning and the truck spawn warnings from the unload
exercise remain visible. The 179 core and 227 additional file hashes
matched before and after the run. The server stopped.
This case uses pre-physics transforms. No live picks, player tests or
Workshop update were part of Task 7.

Against `e9abcd0`, 6,307 of 6,317 loader records matched. Every changed
record previously reported that fixed yaw was forbidden. Valid fixed
pins are accepted, anchors still reject pins, out-of-range angles get
the bounds error and incomplete fixed offsets still fail. In separate
scratch copies the targeted tests caught reversed rotation order,
using the orientation source as reference, reversed yaw, dropping height
from a fixed inverse for ground and accepting yaw with explicit axes.

**Independent review.** Astra passed the result on 2026-12-15. An
independent .NET Framework probe also passed 2,000 nested placements
on a tilted radial map at world coordinates of 10⁸ m. Task 8 must
establish that both pieces share the supplied map.

### Phase 11 Task 8 live selection

**World operations, 2026-12-15.** The [approved plan](plans/2026-12-15-phase-11-task-8-live-selection.md)
is commit `2d3f604`. `SelectionService` keeps one parent per admin.
The local player hosting an offline or online world can call it directly
without a signal peer. A guest needs a verified player instance, sender
and peer. Changing worlds, disconnects, a replaced peer or lost permissions
end the selection when observed. A failed pick leaves a valid parent
alone. Only selected parents have event handlers. A split, merge,
mechanical membership change or close invalidates the watch immediately.
The 60-tick sweep checks ownership and event flags. Measurements verify
the actual member instances and rebuild both poses. There is no idle
world scan. Startup requires successfully loaded tracking.

**Picking and frames.** A supplied unit ray reaches 150 m from the
camera. The nearest obstruction wins, apart from the requesting
character. The block follows from the hit as for the game's welder, see
[which block a hit belongs to](#which-block-a-hit-belongs-to). From inside
the bed the game returned an obstruction. The service never looks through it.

Mechanical links define the piece. A locked gear on a separate bed
remained independent. A tracked piece must account for every surviving
original grid exactly once. The first surviving builder with the
most blocks supplies the reference. Unknown blocks left in the file
count. The selection matched the actual builder index and transform
on the Farm pieces and on Rail Bridge 1A (index 8 of 18 grids). The stored
key cannot prove historical geometry after a content change. A live
piece uses the current blocks in stable order and the loader's frame
calculation, including any requested overrides. Helpers still affect
its box. Motion above 0.1 m/s or 0.01 rad/s on any member sets a warning.
Ground requires one shared natural gravity provider and a valid radial
surface map for the current pivots. A static child always needs ground
and skips the survey. A fully dynamic child can use explicit fixed in
space. See [Task 7](#phase-11-task-7-relative-placement) for XML limits.

**Calibration.** Scratch copies of the [Task 1 probe](#phase-11-task-1-probe)
on EarthLike repeated the 0.148 m rise over 4 m. The 5 × 5 resting plate
had all undersides, seven terrain contacts at 50–53 mm and nine missing
external hits at both 120 and 300 ticks. Longer, reversed and shorter
window casts gave the same seven. A 6 cm offset gave eleven. Eight
nearby positions gave 15, 14, 14, 14, 12, 12, 16 and 12 of 16. The
cause remains unresolved. A displaced ray samples another point.
A missing ray therefore prevents an automatic choice.

The controlled deck readings were about 2 mm above the requested gaps.
For −101, −100 and −99 mm we read −98.98, −97.99 and −96.99 mm.
For +99, +100 and +101 mm we read +101.01, +102.02 and +103.01 mm.
Use a 100 mm limit with 3 mm of uncertainty on either side, including
the boundaries. Require at least two contacts. Prioritize up to eight
wheels and the lowest blocks in a 4 × 4 partition. Select the lowest
candidate first and discard every other candidate closer than 10 cm
horizontally. Break depth ties in favour of wheels. Each column gets
one upward underside cast and at most one downward cast. The latter
starts 150 mm above the underside and ends one metre below it. Ignore
the entire child group. If an external grid or terrain overlaps the
underside by more than 103 mm within that cast, the column is unresolved.
Other objects above the window still cannot mask a floor. Otherwise
take the first eligible support. An observed gap below the window is
distinct from a missing return. Conflicts, missing
evidence or excess wheels require an explicit choice. Thin supports
between samples can still escape detection.

**In game.** At both readings the station's moving wheel and deck
selected the same seven grids and gave ground without probes. The
separate seven-grid cart on that deck gave fixed through its wheel
and chassis, with six grid contacts in thirteen columns. The terrain
cart gave six terrain contacts and the slope gave sixteen. The
airborne plate and half floor both required a choice. The latter had
ten grid contacts and six terrain contacts. The independent parent
remained selected. The cases also exercised a falling parent, two owners, split, merge, close, the
real tracked Farm hangar pivot and two children. An extra expected
member in a private copy of the Farm record caused refusal. The cases
use injected callers and supplied rays. Task 9 still needs actual
camera, host, guest and paste checks.

**Cost.** Limits per piece are 64 grids, 8,192 slim blocks and one
million bounding cells summed over members. Refuse more than 256 hits
per cast. The game can visit more entries internally. A .NET Framework
probe averaged 50 shuffled reads of prepared snapshots with synthetic
hits after five warmups. Resolving and surveying 8,192 blocks took
9.3 ms and about 334 kB for one grid, 8.3 ms and 374 kB for 64 grids.
The 8,193-block and 65-grid inputs failed before sampling. The numbers
exclude game enumeration, physics, the second piece and delivery.
Retain request limits in Task 9 and check real large builds before
raising these ceilings.

**Verification.** The build produced zero warnings and errors. Both
generated schemas matched. All 3,583 unit tests passed. The two
Torch starts passed 38 and 6 cases. The reports are `2026-12-15T12:57:05.6676187Z`
and `2026-12-15T13:00:13.7146100Z`. The before and after manifests matched for 188 core
files and 231 additional files.
See `..\SY-Phase11-Work\Task8\Suite-20261215-135631` for the reports,
Keen logs and hashes. The sibling folders contain calibration logs,
`Bench` and `Regression-135651`. Seven scratch changes each failed their
targeted tests. They used the wrong reference, followed connector
links in the adapter, reused a stale parent, probed a static child,
masked a floor, ignored an overlapping deck and accepted missing rays.
The connector check reads the adapter source. The gear check uses a real locked pair.
Both starts loaded content without errors or warnings and recorded
zero session jobs. The logs show the expected trash-removal and
cancelled truck warnings and Keen's missing DemoComponent definition.
Torch stopped after the run. There were no player or Workshop changes.

**Review fixes.** Astra found that replacing one sample could leave
two columns just 6 cm apart. The new regression failed in both input
orders before the fix. The original reproduction now reports one
contact and uncertain support. Astra also found that failed startup
could release tracking while leaving selection accessible. The shared
engine teardown now stops selection first. A scratch Torch run threw
immediately after selection started and verified that selection, access
and tracking all cleared. See `Bench\vote.txt`, `overlap-before.txt`
and `Smoke-Live8Start\Keen-1.txt`. The results above include both fixes.
A fresh independent Astra review passed both fixes and verified the
earlier run (`Suite-20261215-132101`) and all 419 file hashes.

**Further review.** Fable passed Task 8 with no blockers. The builder
comparison on Rail Bridge 1A verifies how Keen places the grids.
Selection has a separate limitation. The
tracked bridge and three carts form four mechanical groups. Task 8
requires all surviving prefab grids in one group, so every pick of
this tracked structure fails. [Task 8a](plans/2026-12-14-phase-11-authoring-and-settings.md#task-8a--prefer-a-static-grid-for-measurement)
addresses this separately.

**Overlapping deck.** Fable reproduced a synthetic deck 114 mm above
the underside with terrain 85 mm below. The old filter discarded the
deck and exported a ground pin. Seven new test cases failed before
the fix. Either hit order now gives uncertainty and no pin. With the
same terrain, a 95 mm overlap gives fixed and a 100 mm overlap stays
uncertain. One unresolved column among fifteen clear contacts prevents
automatic placement. The author can retry with either explicit mode
on the same parent. The cast length and contact tolerance are unchanged.
Clearance beyond one metre can still give an unresolved ray. See
`Support-BEFORE.txt` and the final suite above. Astra independently
verified the fix and all 419 hashes from that run. The exact overlap
uses synthetic rays. The Torch fixtures cover the usual deck, terrain,
mixed and airborne cases.

### Phase 11 Task 8a static measurement references

**Author workflow.** [Task 8a](plans/2026-12-15-phase-11-task-8a-static-reference.md)
was planned in `91a6a5c`. A building and a truck spawned from separate
slots still give a pin. A vehicle included in the building's
prefab is available for inspection.
A measurement involving that group on either side returns offsets and
orientation with `SelectionOutcome.MeasuredOnly`. It has no pin, XML
or standalone key. An explicit mode cannot make it exportable and
`as` cannot turn it into a slot. Split the source into two structures,
reload, spawn and measure again. Processing can change the vehicle's
axes and removing it can shift the building's pivot.

The host returns the hit and reference grid names and IDs, frame
source, owner key, group index, warning and motion state. Fixed values
carry metres and axes. Ground values carry horizontal metres, yaw in
radians and the current-pivot qualification. Both use the same poses
as export. Only exportable pairs reach `PinXml` and its precision
checks. A successful inspection keeps the parent. A failed pick cannot
replace a valid parent or revive a prior pin. An invalidation carries
the owner, old generation and cause. Losing tracking requires a fresh
pick, which can use a different live frame. Client delivery, drawing,
helper-aware measurements and the equipped panel follow in Tasks 9–12.

**Before creating definitions.** Two hand-built or pasted groups can
produce a single pin with no registered structure on either side.
Keep them mechanically separate. The plain live box includes any helper
blocks. Task 11 extends `as` to apply the definition’s frame overrides,
static requirements and virtual removal rules. Recheck the measurement
if the final prefabs change their orientation, footprint or pivot.
A slot still needs its own reference when the author assembles the XML.

A separate scratch test used an empty registry, two untracked grid
snapshots and supplied support hits. After measuring the rotated shed
and rover it registered matching prefabs, loaded the resulting fixed
pin into the rover slot and planned at a second site. The relative
offset (3, 2.5, 5) m matched within 1 mm and the rover faced right.
See `ManualWorkflow` and `manual-workflow.log` in the evidence folder.
This is additional to the suite and uses no player or clipboard.

**Open wheel clearance issue.** A separate scratch check in
`ManualWorkflow` varied the roll of a 3 × 3 small-grid wheel while
holding its axle fixed. The default live pivot uses the bottom of
the rotated block bounds. The contact rays choose a mode and never
correct a fixed offset. The planner permits overlap with the parent.
With an ideal 0.75 m tyre radius, measuring at 45 degrees and loading
a prefab saved at 0 degrees placed the tyre 0.311 m into the deck.
Reversing the angles left a gap of the same size. Matching angles
gave zero gap within rounding. See `wheel-positions.log` for the
synthetic loader and planner test.

A separate Torch probe measured the attached offroad wheel on the
cart parked on the station deck. At ticks 120 and 300, 24 radial
casts at 15-degree intervals in the wheel plane gave 0.670 m from
the occupied-cell centre to the collision surface. The centre was
0.669 m above the nominal deck face. The 1.5 m square around the
block extends 0.750 m along a face normal and 1.061 m towards a
corner. Its vertical reach varies with wheel roll even when the
circular contact radius stays constant. The 0.311 m spread agrees
with the synthetic example. This is one wheel subtype. The probe
did not spawn a deliberately intersecting vehicle or test ejection.
See `Smoke-WheelRoll8aA/Keen-1.txt`. Preserve the same vehicle pose
when saving and measuring. Check wheel and suspension clearance
before relying on live measurements for other prefab poses.

**Three distinct choices.** The loader still determines orientation.
Keen places the prefab by its first largest surviving builder. For
measurement use the static grid with the largest known block count
after processing, with ties in original file order. Apply its own
`ToPiece` to recover the authored frame. Never elect another grid after
damage. Without a static grid, retain the original builder choice and
require a complete mechanical group. Disconnected all-dynamic pieces
remain unsupported. Pasted and hand-built groups retain live rules.

For static prefabs `GridLinks.Components` joins all surviving mechanical
links independently of the parent tree, which can omit a second holder.
The lowest original index identifies each component. Cycles are safe.
Ambiguous endpoints leave separation unproven and require the complete
piece. Only the picked group needs live reads and watches. Missing
attached members, joined groups and mixed tracking are refused.
For a whole structure the box and pivot always include the original
layout. Other groups return to their prefab positions on spawn. The
warning follows from the loaded definition without scanning siblings.

**Rail Bridge 1A.** The loader finds four components across 18 prefab
grids. Original index 0 is static and index 8 supplies Keen's spawn
transform. In the first Torch trial the tracker actually had 19 rows.
After processing removed ten helper blocks from the bridge, the game
split its remaining 200 blocks into two static grids of 133 and 67.
Both had the original transform. See the diagnostic run in
`Smoke-Bridge8aB` for their cells and matrices.

The tracker records an early split as index −1 only for a builder
that lost blocks. Here the static reference is the sole possible
source. Allow those extra rows only for a proven multi-group prefab,
with the original row present, valid identities and room for the
fragments in its block count. Never select a −1 row. A hit on the
67-block section asks the author to aim at the original section.
If multiple surviving builders lost blocks, the origin is ambiguous
and the selection fails. Neither tracking nor its save format changed.

The `clusters-tracked` case now spawns the bridge, checks the authored
pose against the plan, and measures against a separate static target.
Magnetic plates can lock the carts to the deck. A diagnostic teleport
moved the whole bridge by 25 m. The final fixture releases its plates
and checks exactly the five wagon grids are in the physical group
before moving it. The bridge selection, generation and exported pin
survived the move and removal of that wagon. The test confirmed the
other wagon still counted towards keeping the cluster active. The bridge as a ground
child also kept its pin. The wheel and chassis resolved to one wagon
and neither role produced XML. Closing one wheel on the other wagon
caused refusal. These are supplied rays with test owners. The camera
and real clipboard have not been tested for measurement.

**Verification.** A rotated, shifted nine-grid fixture round-tripped
ground and fixed pins through the content loader and planner at a
second site. Two registry snapshots gained only component metadata.
The forced-static hangar has one entry and the linked silo has two
entries in the same group. All other example entries are dynamic.
The recorded placement plans and shipped content stayed unchanged.

Six scratch mutations failed their targeted tests. They used Keen's
reference for measurement, allowed a damaged subset, exported a group
as parent or child, and suppressed each of the two new warnings.
See `..\SY-Phase11-Work\Task8a\Regression-151329` and
`mutations-final.log`. The final build, schema checks and both server starts
are recorded below.

Both generated schemas matched and the build reported zero warnings
and errors. All 3,613 unit tests passed. The two Torch starts passed
38 and 6 cases. The reports start with `2026-12-15T14:20:21.1192056Z`
and `2026-12-15T14:23:30.6999943Z`. Before and after hashes matched
for 188 core files and 234 additional files. The logs show zero
content errors, content warnings and session jobs. Torch stopped.
See `..\SY-Phase11-Work\Task8a\Suite-20261215-151947` for the
output, both reports, manifests and matching Keen excerpts.
Astra passed the implementation review and the final recheck of
the remaining cart assertion and test evidence. The additional wheel
radius probe followed that review.

### Phase 11 Task 9 measurement delivery

[Task 9 plan](plans/2026-12-15-phase-11-task-9-measurement-delivery.md)
approved in `24d1d4d`. The active view now drives a private measurement.
Aim at a solid face of a parent and enter `/sy measure parent`. Aim at
a separate child and enter `/sy measure`. Re-aim and repeat without
selecting the parent again. Automatic mode explains the support it
found. An uncertain result leaves the clipboard alone. For a dynamic
child, `/sy measure fixed` preserves the full relative pose and
`/sy measure ground` keeps horizontal offset and heading on a shared
ground map. With no natural gravity the hint offers fixed only.
Use `/sy measure clear` even without a camera.

A hand-built pair needs no content IDs for a single pin. The optional
`as "Mod/Structure ID"` applies loaded overrides to a live frame. It
does not run prefab processing on the live build. A tracked piece
can only confirm its own ID. An included wagon in either role gives
values, the owning structure and a remedy, without XML. Its original
bridge can still export against a separate structure. The session
debug log can record the hit grid, block cell, definition and
reference grid. Clipboard contents stay private.

**Grid selection after the player check.** Hendrik could measure
the drill ship in `SY11 Measure Local`. The Constructor and the
other parked ship returned “Ambiguous or missing block”. The picker
had already identified the grid. For most refused test rays it
could not exclude the enlarged world bounds of a neighbouring block.
The message did not indicate actual damage or missing blocks.

Hendrik approved grid selection without requiring an exact block for
measurement. Keep both identity fields absent when the lookup finds no
block. Cell zero remains a valid known location. The parent receipt
remembers the original pick.
Refresh the full mechanical group and frame without requiring the
original block to remain. Do not infer a block from that receipt for
loot or processing tools. A tie between distinct surfaces still
requires a new aim.

In `Smoke-Author9A` and `Smoke-Author9B`, replayed the same 100
aims per grid in disposable copies of the creative template. Used
20 block centres from each of five directions. Of 188 original block
refusals, 154 came from competing model bounds and 34 from the
intersection cross-check. The constructor went from 37 intended
grid hits to 93. The drill ship went from 30 to 95 and the third ship
from 33 to 98. Eight rays hit another grid first and six were refused
in the revised run. The game still resolved 100 exact blocks. No new
block identity was attributed to the other 186 successful picks.
These samples are scripted rays, separate from the player's aims.

**Execution.** In the installed game (01_211_019),
`MySandboxGame` processes network traffic and GUI input in the update
path. `MyAPIUtilities` invokes the chat delegate directly.
`MyModAPIHelper.MyMultiplayer.HandleMessage` derives the secure sender
and server direction from the event context. The authoring probe
and the game HUD both read the active camera. Capture its world
translation and forward once per pick, with the same 150 m reach.
A server cannot independently confirm a guest's view. It verifies
the caller and resolves all obstructions, hits and frames itself.

Local hosts call the selection service directly, including online
with guests. They need no signal registration or packet loopback.
Guests use `SYME` v2 on reliable channel 21341. The `SYRP` report
format is unchanged. Check the current peer, player, access and
sequence on the server. A visibility change alone leaves the peer
current. One queued operation per peer, eight in total and one
guest operation per update. Allow one guest pick per 15 updates.
Clear can supersede a queued pick. Server work expires after 60
updates and client requests after 600. Deadlines use simulation
updates, including when a world runs slowly.

A request number, GUID, operation and connection or local session
identify an answer. The parent receipt adds its own request GUID,
generation and stable parent identity. Losing a parent selection or
clear reply requires reselection. A failed replacement with the same
generation keeps the parent. A stale selection, expired reply, changed
mapping or wrong message family cannot grant a copy. Both paths use the
same typed values and validate the role combination. Guest packets are
limited to 4,096 bytes and carry numbers instead of markup. Format
one pin locally with Task 7 precision checks. A newer report or
child command cancels the previous copy. Repeat the command to retry
an observable clipboard failure. A normal return from the game's
void clipboard helper still requires a paste to verify.

**Automated evidence.** Under `..\SY-Phase11-Work\Task9` see
`Suite-20261215-162041`. Both schemas matched and the build had no
warnings or errors. 3,665 x64 unit tests passed. The two Torch starts
passed 38 and 6 cases at `2026-12-15T15:21:39.5577483Z` and
`2026-12-15T15:24:53.0052650Z`. Both had zero content errors,
warnings and session jobs. All 193 core and 237 additional file
hashes matched after the run. The server stopped. The injected
clients exercised the actual selection adapter on parked and
terrain-supported carts, mixed support and the bridge. Both wagon
roles kept the clipboard marker through a late export. See
`Regression-162127` and `mutations-access.log` for twelve deliberate
regressions covering sender, generation, eligibility, ticket, parent,
copy ownership, overlapping grids, duplicate primary groups, access
loss, failed previews, absent hit cells and a queued replacement during a sweep.

The first review found missing consistency checks across grid roles,
an observed demotion that could leave work alive until the next sweep
and a stale preview after a clipboard exception. Those paths now
reject overlapping hit/reference IDs or two primary groups of one
piece, retire the denied owner's queue and selection immediately,
and clear only the failed preview. The next review found that a
queued From could survive a demotion first observed in a sweep.
A lost owner now also loses pending work, including when a report
check observes loss of access. The replay counter stays with the
peer. The tests cover promotion before the next update.

In the separate `ManualFinal` fixture the hand-built shed and rover had no
registered definitions at measurement. Direct and guest paths returned
byte-identical fixed pins. Loading them into matching structures at a
second site reproduced the offset (3, 2.5, 5) m within 1 mm and the
right-facing rotation. The fixture supplied camera, support and
clipboard. Fifty guest commands using prepared snapshots of a
7,921-block parent and 16-block child averaged 348,154 allocated bytes
and 4.36 ms including the test harness. This excludes game enumeration.

In `Smoke-Delivery9A/Keen-1.txt` eight supplied guests queued picks on
a real 7,921-block plate. A simulated queue drained in eight server
updates. This scratch probe invoked the updates consecutively within
one test tick. Initial selection peaked at 14.35 ms. The two passes
refreshing that parent and automatically measuring a wheeled cart
peaked at 6.58 and 5.89 ms per operation. These timings do not include
network latency or measure a full simulation tick.

**Automatic support on irregular builds.** In `SY11 Measure Local`
Hendrik found the revised picker more reliable with explicit fixed
placement. Automatic mode still refused parked ships. In a separate
copy of the template, `Smoke-Author9C` found five grid contacts of 12
samples on the drill ship, one of 16 on the Constructor and three of
14 on the other ship. No terrain contacts. The upward ray sometimes
missed the sampled block's collision surface. On the third ship seven
downward rays missed the one-metre range, then found the deck at
1.04–1.98 m in a longer diagnostic cast. These samples were under
high sections of the hull.

All seven landing gears were unlocked. Prioritizing their centres
and looking three metres down in `Smoke-Author9D` still missed some
undersides. Two off-centre samples on each gear and connector in
`Smoke-Author9E` found nine clear contacts each on two ships, still
only one on the Constructor. A diagnostic 9 × 9 sweep around each
of its two landing gear centres in `Smoke-Author9F` found minimum
gaps of 125 and 129 mm respectively. This exceeds the current
100 mm window. The diagnostic probes did not change production
contact tolerance or bypass uncertainty. Task 9 now explains the
miss, counts grid and terrain contacts and gives the manual modes.
Use `/sy measure fixed` for a parked dynamic ship on a platform.

**Player checks.** The disposable creative world `SY11 Measure Local`
uses local copies of all 193 core and 21 example files. The stock
client loaded 14 structures, five pools and two themes with zero
content errors or warnings. Hendrik tested `Measure-01` and
`Measure-03` offline. The revised picker worked better with explicit
fixed mode. The automatic support issue is assigned to the separate
[Task 9a investigation](plans/2026-12-14-phase-11-authoring-and-settings.md#task-9a--recognize-support-under-irregular-builds).
The offline package was subsequently refreshed to `Measure-04`.
The final review passed after the sweep and report access changes.

**Workshop and pause.** With Hendrik's approval, after the suite
and independent recheck, updated only the existing Unlisted core
item `3856055120` to `Measure-04`. Its manifest SHA-256 begins
`933ECD93ADBC`. See `update-Measure-162612.txt` and
`verify-Measure-162613.txt`. The dedicated test instance downloaded
all 193 core and 21 unchanged example files with matching hashes.
Hendrik requested a pause during startup. Stopped the player server
before a client joined. The original configuration hash matched,
both servers were stopped and UDP port 27017 was free.

**Dedicated client, Measure-04.** At Hendrik's request the player
server resumed on loopback with an admin entry and no password.
The server and stock client both matched all 193 core and 21 example
files, with no extras. See `Measure-04-02-Server-hashes.txt`,
`Measure-04-02-Client-hashes.txt` and `Measure-04-02-server.txt`.
Hendrik selected EarthEasyStation, measured Deterrent mk.1 with
`/sy measure fixed` and confirmed the pin pasted correctly. After
disconnect and autosave the player server stopped and its configuration
matched the original. The dedicated client ground paste, positive
cockpit and camera block hits, and online host and guest checks
remain separate observations.

**Chat cleanup, Measure-05.** The screenshot of that session showed
long numeric entity IDs crowding out the grid count and the two
rotation vectors running together. Keep those IDs in identity checks
and debug logging. Chat now uses names, numbering duplicates only
within the reply. A distinct reference gets its own row. Parent and
Measured precede the values. Forward, Up and ground yaw start on
separate lines. The helper warning appears once for identical warnings.
The XML formatter and numeric precision are unchanged.

The compiled formatter with the screenshot values yielded seven
rows. Using the installed font metrics normalized to the original
XYZ row, the longest line was about 445 pixels. See `ChatPreview`.
Hendrik confirmed in `SY11 Measure Local` that the revised
`Measure-05` output was readable and fit without wrapping at his
current UI scale. The Workshop item remains on `Measure-04`.

Both schemas matched. The analyzer build was clean and all 3,668
unit tests passed. The two Torch starts at `2026-12-15T17:06:05.6510016Z`
and `2026-12-15T17:09:24.7012122Z` passed 38 and 6 cases.
See `Suite-20261215-180506` for both reports, logs and before/after
hashes. The three deliberate regressions in `Regression-180637`
restored raw IDs, put both axes on one line or removed the first
duplicate label. Each failed its targeted test. Astra passed the
chat recheck against the tested files and the sample output.

### Phase 11 Task 9a irregular support

The [plan](plans/2026-12-15-phase-11-task-9a-irregular-support.md)
covers a dynamic child in its current pose. Chat requires a selected parent.
Automatic fixed keeps all three axes relative to that selection, even
if the child is on a third grid. Automatic ground requires a shared
map and usable headings. The reply explains that the planner sets
pitch and roll again. A missing heading after a terrain hit is an
export failure. No automatic fallback copies a different pin. Static
pieces and explicit modes still skip the survey.

**Calibration.** Evidence below is under
`..\SY-Phase11-Work\Task9a`. In `Smoke-Ground9aB`, the original pole
plate again had only seven terrain returns from 16 columns. A diagonal
one-degree tilt through an independently estimated surface point gave
128 returns in 128 casts including repeats. Some directions still
missed. On matching hits, the single-hit convex option moved the
reported surface about 49–50 mm. The production list cast retains
possible obstructions. It uses two opposite tilts of about one degree.

The powered starter ships had thrust and unlocked feet. A 125 mm
reading at a Constructor gear did not establish support. After
disabling thrust and connectors in a disposable copy, lifting 250 mm
and letting the ships settle, all three reported the correct station.
At tick 390 in `Smoke-Ships9aF`, the drill ship, Constructor and
Deterrent gave 2, 5 and 6 deck patches respectively. The original
powered poses all required an explicit choice. For a hovering ship
use `/sy measure fixed` or let it settle first.

**Survey.** Use every mechanical member's current transform. The
largest member by block count, with grid ID breaking ties, defines
the horizontal sampling axes. Switch to its Up when Forward points
along gravity. Generate positions from occupied cells, including low
edges, corners, thin panels, wheels, gear shoulders and connector rims.
For builds over 128 blocks retain two low ordinary blocks per bin in
an 8 × 8 footprint plus up to eight wheels and 32 fittings. Too many
wheels or fittings require a choice. Select up to 24 positions by
depth, priority and spread. A candidate point can be in empty space.
In a large hull, give a physical full cube a 50 mm preference when
choosing between low blocks in the same bin. This keeps small feet
among hollow slopes. Prefer full-cube centres only when the drop from
the lowest face centre to the lowest vertex is at most 6 mm.
Keep some centre coverage on partial models even when tilted.
On a tilted full cube or a tilted region retained by binning,
sample 3 mm inside the corners and favour the lowest ones.
These preferences affect only where to look.

On an incline the tread can touch away from the hub. Use the
observed radius and the supporting normal projected into the wheel's
rolling plane to aim another column. A reading up to 500 mm away
can guide that search. It cannot establish contact. If a wide tyre
has a recessed centre, also try a tread strip 19% of the occupied
width from the centre. Each additional position consumes the same
budget and requires a fresh child hit and two external readings.
The offset is a sampling heuristic, calibrated on the small-grid
5×5 tyre. It does not change the pivot or the gap tolerance.

Cast upward from 2 m below each position to 4 m above. Ignore members
of the child on the two external casts. Check from 150 mm above the
actual underside to 1 m below. Check the nearest surface and overlap
before considering the next one. Confirm a contact from another
direction through that external point, allowing 5 mm of disagreement.
Measure separation along the surface normal. The resting estimate
is 0 mm for armour and 50 mm for terrain, with a residual of
−30 to +8 mm on grids and −26 to +8 mm on terrain.
The initial overlap check also rejects more than 30 mm along the
tilted ray. On a slope this can be stricter than the normal limit.
Astra calculated that 26.42 mm of normal penetration on a 30° deck
can measure 30.30 mm along the ray. Such a pose can require manual
fixed placement. This example is geometric, without a game replay.
Group readings closer than 100 mm horizontally for
the count while retaining conflicting identities. These are geometric
estimates. Neither weight nor a small gap inside the tolerance can
be established from these casts. The physics API builds the full
hit list before the adapter can reject more than 256 hits.

**Competing surfaces.** Check the neighbourhood once per request with
a confirmed patch. Limit the search to a 64 m radius, 128 entities,
four voxel roots, 16 grid queries and 8,192 block and member pairs.
Allow one cell per side plus 100 mm in the initial grid search.
The detailed search of a neighbouring grid has a separate 16 m
radius limit including that padding. For two large grids this
leaves 10.9 m for the child's world box half-diagonal. Exceeding
it beside a building can prevent an automatic ground decision.
Then compare each candidate block with each child member in their
own orientations. Include the occupied cells and the local model
bounds of blocks with entities. Retain a 100 mm margin. A large
building within the initial search can be clear of the actual build.
Record the actual external grid ID only if exactly one grid remains
and there was no tie. Another possible grid or incomplete grid-only
search can withhold the candidate while allowing fixed. Mixed
support, missing coverage across surface kinds and a second possible
terrain body require a choice. Keep this evidence on the server.
The meter and chat both use the selected parent regardless of which
grid provides support.

A planet near a deck needs a separate check. Use the lowest extent
of all child members as a separating plane, regardless of the floor
material. For stock wheels with equal radial dimensions, project
a cylinder around the live axle. Use the larger of the occupied
cells and the model reach on each axis, including off-centre
models. A custom wheel keeps its box. The search for other grids,
the measured pivot and the spawn calculation retain their boxes.

If that first plane fails, a continuous layer of intact full cubes
covering the projected group (up to 1,024 cells) can provide a
second plane. Require physics, cube topology, a box shape, full
integrity and no deformation. A half block, grate or slope can
support a contact but cannot prove that the entire cell is closed.
Both planes share one read of up to 16,384
full-resolution voxel samples across the actual build bounds, including
the unprojected corners on tilted decks and possible iso-surface
crossings within each voxel cube. Require 100 mm of clearance below
the chosen plane. Insufficient clearance or excessive work can
require manual placement. The voxel estimate assumes an ordinary planet and
the model margins assume conventional block geometry. Unusual modded
collision shapes, terrain edits in progress and very dense scenes
remain limitations.

Hendrik accepted uncertainty for unresolved overhangs. In
`Smoke-Ground9aM` one sampled clearance was 45 mm and a dense
scan found less than 1 mm elsewhere. In `Smoke-World9a4` all
12 overhangs required a choice, including the three with measured
minimum clearances around 25, 60 and 100 mm. The continuous deck,
pole plate and 24 isolated calibration examples resolved at ticks
180 and 360. Terrain-supported vehicles beside a building can still
need manual mode if its cells lie within the search margin.

**Held-out trials.** Ten separately settled examples per family and
surface, with speed, member count, independent scans and deck removal
checks. Each trial used new poses of familiar small-grid models. The
first trial gave 119 of 120. The second gave 117 and failed the
landing gear minimum on terrain (8/10). After adding shoulder and
mount samples on tipped gears, the next trial gave the following
results on the same poses for both methods. `Smoke-Blind9a3` used
seed 813045. See `HoldoutRules3.txt`, `ScoreBlind.py` and `Dataset.py`.

| Correct out of ten | Old deck | New deck | Old terrain | New terrain |
| --- | ---: | ---: | ---: | ---: |
| Thin panels | 0 | 10 | 0 | 10 |
| Landing gears | 0 | 10 | 3 | 10 |
| Connectors | 0 | 10 | 0 | 9 |
| Suspended wheels | 10 | 10 | 10 | 10 |
| Side, roof and end poses | 7 | 10 | 8 | 10 |
| Slopes and uneven ground | 10 | 10 | 10 | 10 |

The old method refused 62 and the new one refused one connector on
terrain. Neither chose a wrong mode. All 60 decks gave the correct
grid identity. These results concern surface selection only. Poses
can change while settling. Exact rotations of 20°, 90° and 180°,
vertical forward and a combined tilt use synthetic solid geometry
at both cell sizes. A separate game run checked large armour grids
on both surfaces. A 120-pose sample cannot establish reliability
for arbitrary vehicle designs.

The full game fixture then exposed a false ambiguity. The station's
other wheels lay inside the search sphere. Filtering nearby blocks
against the padded child bounds recovered the correct deck from
both wheel and chassis picks (`Smoke-Live9a1`). The first suite,
`Suite-20261215-203421`, recorded the original failure.

The fresh fourth set (`Smoke-Blind9a4`, seed 429513) used the
revised coverage check. The baseline resolved 57, with two landing
gears on terrain and the other counts as above. The new survey
resolved 119 with all 60 deck IDs correct. One tipped landing
gear on terrain required a choice. No wrong mode or identity was
observed. These are separate trials. The one unresolved case
counted against its family in each.

**Review fixes.** Astra reproduced a false positive with a malformed
underside normal and another with contradictory normals at the same
point on one grid. The survey now checks the child normals and the
normal gap on both approaches. Tied hits must agree on contact even
on one grid. An isolated 70 mm pad with 15 mm clearance can give
6 mm along one face normal. If the second face indicates clearance,
the survey cannot count the patch.

In `Smoke-Hard9a1` the inverted plate settled 24.8–26.4 mm into
the deck after a 1.35 m drop. It fell when the deck was removed.
The old 26 mm penetration limit refused this pose. In
`Smoke-Hard9a2` a shorter drop left about 3 mm of penetration.
Allow the observed grid penetration plus 3 mm of scatter, rounded
to 30 mm. Keep the 8 mm clearance limit and terrain calibration.
The same hard drop passed in `Smoke-Hard9a3`. The two-grid deck
gave fixed with no candidate. The child beside the building gave
terrain. The three controlled air gaps measured 22, 62 and 102 mm
and all required a choice. The terrain roof case settled inverted
(Up dot local vertical −0.994). The other terrain plates in this
extra run toppled, so use the held-out poses and synthetic cases
for the side and nose checks.

After the review fixes `Smoke-Blind9a5` (seed 260837) resolved all
120 new examples with all 60 deck IDs correct. The old survey
resolved 57 and refused 63. Neither chose a wrong mode. This trial
used the same fixture families in new locations and poses. It
does not supersede the earlier refusals as evidence of limitations.

**Cost.** On the third trial the median survey took 0.33 ms and the
peak 0.79 ms at tick 360, compared with 0.04 and 0.18 ms before.
On the fifth trial, during other build work, the median and peak
were 0.51 and 2.57 ms. In
`Smoke-Big9a1` both the parent and child had 7,921 blocks. The
direct measurement took 15–27 ms. Two batches of eight guest
measurements averaged about 16 ms each with a peak of 17.7 ms.
The old run (`Smoke-Old9a1`) overlapped other build work and is
unsuitable for a speed comparison. The out-of-game `Alloc` probe
with shuffled blocks and supplied hits measured about 744 KB per
resolve and survey at 7,921 blocks, up from 323 KB. It excludes
game lists, snapshots and voxel reads. These costs apply to a
command only. No idle survey or extra guest queue work was added.

**Before Fable's review.** The first reviewed core repeated all 24 calibration examples,
the cart, the pole and the 12 overhangs in `Smoke-World9a6`.
`Smoke-Ships9aH` confirmed the three powered refusals and all three
fixed results after settling. The same 192 scripts ran in these
probes, `Smoke-Hard9a3` and `Smoke-Blind9a5`. See `FinalIntegrity.log`,
`FinalCheck.py`, `FinalScore.log` and `FinalDataset.log`. Trial worlds
and test mods were archived in `RetiredTrials`.

Both schemas matched. The analyzer build had zero warnings and errors.
All 3,690 unit tests and 44 Torch cases passed in
`Suite-20261215-205019`. Run `2026-12-15T19:51:15.7468067Z` passed
38 and `2026-12-15T19:54:32.2347150Z` passed six on reload.
The cart reported the same station grid from the wheel and chassis.
The mixed plate reported four deck and two terrain patches.
Host and guest delivery ran with supplied cameras and clipboard sinks.
All 195 runtime and 238 other source and tool hashes matched.
All twelve deliberate changes in `Regression-204814` failed the
targeted tests, including malformed underside data, conflicting
faces, missing confirmation and the earlier inverted-plate refusal.
Astra passed the recheck of all four findings, the source hashes,
the final replays and the 120 held-out results.

**Fable's review.** The earlier 120-pose trials used small grids and
decks 12 m above the ground. They did not exercise the example floor
near terrain, large wheels or close large-grid neighbours. Fable
identified these gaps. In `Smoke-Farm9aA` the real processed truck
returned no contacts and the dumpster beside the hangar found
terrain but could not exclude the building. A dense pass in
`Smoke-Farm9aC` found 190 truck contact readings on narrow strips.
The truck has suspension blocks and no attached wheels. None of the
537 source blocks in the hangar is one of the four full armour
subtypes. Better sampling and the clearance test are both needed.

The permanent `farm-support` case uses the planet plan from
`pin-export`. It places the three processed single-grid builders
and checks automatic measurement and explicit XML against each other
at ticks 150 and 360 after creation. It exercises live frames and
supplied tracking rows. The live dumpster lost the remote control
that defines its heading. Its raw grid faces up. The survey must
identify terrain and export must explain the missing heading. The
tracked frame recovers the authored heading and exports ground.
Both frames must export fixed on the truck and identify the hangar.

In `Smoke-Wheels9aB`, sampling only along the middle of the tyre
missed all four small-grid 5×5 cases. `Smoke-Wheels9aC` measured
about 33 mm clearance at the centre and less than 1 mm at a strip
281 mm across the tyre. `Smoke-Wheels9aD` resolved all sixteen
settled four-wheel rigs on 5°, 10°, 12° and 15° decks using 3×3
and 5×5 models at both grid sizes. These rigs use rigidly mounted
wheel blocks. The original matrix also includes suspension subgrids.

**Validation after Fable's findings.** The rules and fixture hashes
are in `HoldoutRules6.txt` and `blind6.txt`. The sixth set
(`Smoke-Blind9a6`, seed 812639) gave 120 correct, zero wrong and
zero uncertain, including all 60 deck identities. The old survey
gave 58 correct and 62 uncertain. This isolates the original six
families. The new checks below are separate and do not inflate those
counts. See `Score6.py` and the matching `Smoke-*` logs.

- `Farm9a6` used a second planet site with the real processed
  builders. Both readings identified the hangar under the truck
  and terrain under the dumpster.
- `Walls9a6` used ten small plates beside large-grid walls at
  different headings with nominal edge gaps from 0.5 to 2.3 m.
  All ten reported terrain. The initial 3.1 m search margin alone
  previously kept the wall in contention.
- `Wheels9a6` used 6°, 9°, 13° and 14° decks. All sixteen rigs
  reported the correct supporting ID and moved on removing the
  decks. In `Rovers9a6` all sixteen terrain rigs reported terrain
  at actual tilts of 2.9–8.0°. An extra run, `Steep9aA`, selected
  slopes before dropping the rigs. All sixteen settled at tilts of
  4.8–15.3° and reported terrain. In the terrain runs the numeric
  label identifies the intended test, and the logged tilt gives
  the angle after physics.

These are checks of familiar models. A different tread profile can
still need an explicit mode. The search uses enclosing boxes, so it
can also refuse when an open frame surrounds empty space. Builds
with more than eight wheels still require a mode. The approved
overhang exception remains in place. The survey never changes the parent.

**Verification after the three fixes.** `Smoke-World9a8` repeated
the 24 calibration examples, pole, cart and 12 overhangs.
`Smoke-Ships9aI` confirmed the powered refusals and identified the
station under each settled ship. `Smoke-Hard9a4` checked the inverted
plates, multiple decks, one supporting ID and the raised controls.
See `Replay6.log` and `Integrity6.log` for the replay and source checks.

Both schemas matched and the build had no warnings or errors.
All 3,699 unit tests and 45 game cases passed in
`Suite-20261215-212913`. Run `2026-12-15T20:30:02.4970590Z` passed
39 including `farm-support`. Run `2026-12-15T20:33:26.5194318Z` passed
six on reload. All 195 core and 240 additional hashes matched.
Each of the sixteen mutations in `Regression-212423` failed its test.
They include removing the wheel correction, skipping the tread strip,
dropping the solid foot and ignoring protruding model bounds.

Astra passed the recheck of all three findings and identified five
thin panels where the separate 40 mm diagnostic scan missed the
contact band. A 7 mm diagnostic replay in `Smoke-Fine9aA` found
all five contacts. The three deck gaps were within 0.002 mm of zero
and both terrain gaps were within 0.11 mm of 50 mm. The logged
positions and vertical components of Up and Forward matched the
originals. See `Fine.log`. This repeat adds no new scored poses
and the dense scan runs only in the disposable test harness.

**After Fable's recheck.** The 260 mm centre preference crowded
out the low edge on a tilted 240-block hull. Removing centre
coverage on all tilted models then lost the drill ship in
`Smoke-Ships9aJ`. In `Smoke-Ships9aK` five variants ran against the
same settled ships. Keeping the 105 mm centre preference on
partial models recovered two contacts on the drill ship. Limiting
that preference to gears and connectors missed both. In
`Smoke-Ships9aL` the final version identified the station under
the drill ship, Constructor and Deterrent with 2, 4 and 6 patches.

`Hull-Replay4.log` records Fable's synthetic box tests with
full cubes marked as in the live snapshot. All 288 combinations
resolved across four hull dimensions, two grid sizes, nine angles,
edge and compound tilts and both surfaces. These are geometric
checks. They do not establish contact rates on rough terrain.
The permanent tests cover the 240-block hull, partial models,
tilted axles, protruding models and unknown wheels. The game
fixture checks full and half cubes and six real suspension wheels.

The first loose tyre kept moving. Pairs of rigidly mounted stock
small 5×5 wheels settled at zero speed. In `Smoke-Spin9aB` the
model extended past its cells, so relying on cell size alone
would have left the square box in use. In `Smoke-Spin9aD` the
round bounds reached about 1.266 m below the axle at both spin
angles. The box reached 1.790 m at 45°. All eight half-block
decks gave the right ID. Repeating the survey with square bounds
on the same builds refused all six turned cases. No half-block
floor qualified as a complete layer.

On the four lower full-cube decks the whole-build plane failed.
The second plane resolved three. At the fourth site the voxel
clearance bound was 64 mm. Both surveys refused that site and
withheld the ID. This is a conservative bound over the read volume,
not a measured terrain contact. All twelve rigs moved when the
decks were removed. The round bounds apply only when excluding
terrain. Task 10a will compare these bounds to the saved pivot
and check the automatic result on respawn.

**Final replay after the hull and wheel changes.** `Smoke-Blind9a7`
(seed 470239) gave 120 correct, including all 60 deck IDs, on
new poses in the original six families. The old survey gave 54
correct and 66 uncertain. The new median and peak were 0.34 and
0.85 ms at tick 360. The 40 mm independent scan missed the contact
strips on G0-3 and G0-6. A 7 mm replay in `Smoke-Fine9aB` found
both within 0.002 mm of the deck at the same recorded positions
and vertical components of Up and Forward. See `Validation7.log`.

`Replay8.log`, `Score8.log` and `ScoreSpin.log` cover the replays
of the ships, 24 calibration examples, pole, cart, 12 unresolved
overhangs, inverted and raised controls, Farm children, ten walls,
48 inclined or terrain rigs and twelve pairs of wheels near terrain.
`Smoke-Spin9aE` repeated the earlier clearance results.
`Integrity8.log` records the source comparison for all eleven runs.

The first suite used a nonexistent small-grid half block in the new
test. The missing-cell check caught it. The fixture now verifies
the actual `HalfArmorBlock` before checking its classification.
Both schemas matched. The clean build and 3,714 unit tests passed
in `Suite-20261215-222637`. Run `2026-12-15T21:27:09.7893839Z`
passed 39 cases. Run `2026-12-15T21:30:31.0343444Z` added six on
reload. All 196 runtime and 240 other hashes matched. Each of the
20 deliberate regressions in `Regression-221412` failed its test.
Astra independently matched all 436 hashes and passed the recheck
of the three changes, hull and wheel evidence and held-out poses.
The disposable trial worlds and mods are archived in `RetiredTrials`.

**Fable's final review passed.** In Fable's synthetic contact tests,
unresolved readings fell from 136 to 78 of 2,880 on mixed shapes
and from 148 to 78 of 4,800 on solid hulls. One previously resolved
566-block winged hull at 12° now required a choice. On a cross-slope,
a raised downhill wing can lie lower along gravity than the belly
that carries the weight. The survey can spend all 24 positions on
the wing. At 12°, 20 of 152 readings on large-grid winged hulls over
128 blocks were unresolved. No wrong mode appeared in these tests.
The simulation supplied the true nearby surface, so it only tested
sampling. This is a known reason to select a mode manually.

Fable measured tread corners up to 28.4 mm beyond the estimated
cylinder on the large `Wheel3x3` and 3.1 mm on the small 5×5.
Allowing for the observed 50 mm terrain offset leaves about 22 mm
of the 100 mm margin in the worst measured case. This is an estimate.
Account for tread reach before reducing that margin. Nearby grids
still use boxes and can cause a refusal or withhold the supporting ID.

The permanent test distinguishes full and half cubes. When the
layer proof next changes, exercise the entire fallback in game.
Start with a floor where only the intact layer can exclude terrain.
Verify that a hole, a damaged cube or a half block under the
footprint each invalidates that proof.

**Offline stock-client test, 2026-12-16.** Hendrik reported that
the measurement and paste test worked in `SY11 Support Local` with
the verified 196-file `Support-04` package (manifest SHA-256 starts
`1D875A5322BC`). The checklist covered automatic fixed on the three
starter ships and ground on the rover, thin feet and inverted build.
`SpaceEngineers_20261216_004718585.log` confirms the world and core
loaded. The clipboard result comes from Hendrik's report. Separately,
the automated replay in `Smoke-LocalPlay9aA` produced all six expected
pins at ticks 150 and 390. The Workshop item remains on `Measure-04`.

### Phase 11 Task 10 measurement previews

[Plan](plans/2026-12-16-phase-11-task-10-drawing-previews.md) at
`2bf1265`. The client draws a cyan **Parent** while the selection remains
current and an amber **Measured** for 1,200 simulation ticks from
confirmation. Another attempt drops Measured immediately. Both request
timeout and the window for access refusals remain 600 ticks. The
drawing branch runs independently of signals. A dedicated session
creates neither a measurement view nor drawing resources.

**What follows the grid.** Each role retains the reference grid's
transform into the measured frame, its sorted mechanical member IDs
and two pairs of box endpoints relative to the pivot. The first box
is the effective footprint. The second shows processed block bounds
when different. The heavier bottom edges and diagonals lie at the
footprint's minimum Y, even if a pivot override moves zero outside it.
The reference moves the whole snapshot. Re-measure after editing,
moving an articulated part or changing suspension. Ground still stores
XZ and yaw. A tipped preview shows the observed pose.

**Private delivery.** A host gets the result directly. A guest receives
one authenticated `SYME` v3 answer. The optional drawing payload costs
120 bytes plus eight per member per role. At 64 members each the two
roles add 1,264 bytes. If that would exceed 4,096 bytes, both drawings
are omitted and the complete base answer still reaches chat and the
clipboard. An oversized base answer fails. Neither drawing code nor
grid events can export XML. A prefab group remains measure-only in
either role.

**Lifetime.** The server checks selected rows on the 60-tick sweep
without walking blocks. A lost parent has its own receipt tied to the
original connection, parent request and generation, even if a report
cancelled the child copy. The client verifies actual mechanical members
and follows the reference only. A replication gap hides the affected
drawing and retries at most once in 30 ticks. A confirmed split, merge
or extra member retires that view. Server selection remains authoritative.

**Player observation.** Hendrik saw EarthEasyStation and Constructor
in `SY11 Support Local` using `Preview-01` (201 files, manifest SHA-256
starts `39714D3636B3`). Measured expired while From stayed. He confirmed
real fixed and ground pastes. The screenshot showed a cyan box edge
behind the first label and question marks where separators belonged.
The revised build uses explicit middle dots, leaves the helper warning
in chat and keeps numeric rotation in chat and the pin. Task 12 can
reuse the role data in its equipped panel with a contrasting background.

**Review and regression checks.** Evidence is under
`..\SY-Phase11-Work\Task10`. The first run `Suite-20261216-012907`
passed 3,745 unit tests and 39 + 6 game cases. Astra reproduced two
invalid replies, a height-only resize issue, a tag over the reticle
and a missing explanation when both roles were parts. The client now
rejects impossible group sizes and child identities belonging to the
known parent even on the short reply. The layout refits at either
dimension change and rechecks the reticle after separating tags.
The part message explains prefab positions. Switching between two
admin identities also retires the old view before drawing.

`Suite-20261216-013738` passed 3,752 unit tests and 39 + 6 game cases
with those fixes. Astra's recheck found one further malformed result.
Only a static base supports grouping in the tracked frame. A grouped
base therefore requires ground. A fixed reply claiming otherwise now
fails before a copy. `bench4.log` records all six original probes
passing with the shorter HUD, plus an interrupted binding and the
session's Draw body with throwing signal and preview adapters. Astra
replayed the malformed fixed reply on both builds and passed the
guard after confirming that the new build left the clipboard and
preview untouched.

**Final automated run.** `Suite-20261216-014655` built cleanly. The
two editor schemas matched and 3,753 unit tests passed. The first
start at `2026-12-16T00:47:25.6021520Z` passed 39 cases. The restart
at `2026-12-16T00:50:43.2571274Z` reached 45 cumulative. Both sessions
were free of mod errors and exceptions. The existing live selection
and bridge fixtures captured line and label calls for real grids
through simulated host and guest requests. The dedicated session had
no preview renderer. `Check4.log` verified 201 core and 242 other file
hashes. All nine changes in `Regression-014657` failed their targeted
tests. The 201-file `Preview-02` package (manifest SHA-256 starts
`A878C883CFE3`) was installed and verified in the disposable offline
core. After Hendrik approved the package, only Unlisted core item
`3856055120` was updated. `verify-Preview-021042.txt` records 201 files
and Unlisted visibility. Compare both downloaded manifests when the
dedicated player session runs.

**Fable review.** Passed on `d4ffb48`. With single-grid selections the
probe measured 128 extra bytes per role and no traffic over 1,100
drawing ticks. The host used direct calls. The bridge game capture
checks segment counts and finite nonzero edges. Exact corners are
covered by unit tests. The offline checks below cover real topology
changes. Guest replication remains open. The parent can blink for one
frame on a new attempt. When the drawing payload exceeds the packet
limit, the parent stays selected but its box stays hidden until a fresh
result supplies geometry.

**Cost.** `Cost4.txt` records 20,000 warmed calls per state on the pure
view, with a stub binding and a counting canvas. Each build used 8,100
blocks. The view and layout allocated zero bytes during the timed loops.
Figures are microseconds per call. A zero median was below timer
resolution. Peaks include scheduling delays. These figures exclude
actual grid lookups, fonts, game rendering and GPU cost.

| State | Update median / peak | Draw median / peak | Lines | Labels | Shadows |
| --- | --- | --- | --- | --- | --- |
| Idle | 0 / 6.9 | 0 / 0.1 | 0 | 0 | 0 |
| From | 0 / 0.9 | 0.4 / 12.6 | 14 | 3 | 3 |
| Both | 0 / 0.1 | 0.8 / 66.7 | 28 | 7 | 7 |

A distinct footprint override adds 12 lines per role. See the
[dedicated checkpoint results](#task-10-dedicated-checkpoint) for the real guest checks.

### Hangar B clearance on tilted builds

Hendrik moved and rolled KCLang Truck #03 in Hangar A. The second
fixed pin placed it about 104° from upright. Reloading that pin and
spawning Hangar B changed the player's measured offset by 0.66 mm.
Forward and up differed by less than 0.007° each. Fixed placement worked.
Automatic measurement refused because terrain might also support it.

The isolated replay recorded two grid contacts and zero terrain contacts.
The lowest corner of the truck's combined box projected 121 mm below
the occupied geometry. This left 42 mm of conservative terrain clearance
against a 100 mm requirement. Projecting each block's occupied cells
separately gave about 102 mm. Keeping protruding model bounds separate
as well gave 163 mm. These estimates use the same voxel data and
margin. They bound clearance conservatively. They do not measure the collision mesh.

**Geometry.** `BoxProjection` converts one world axis to grid coordinates
once. Projecting the extreme corners gives the interval of any local
box along that axis. Use the same axis and origin when comparing grids.
`SupportEnvelope.Lowest` takes the lowest projection across all members,
blocks, protruding model bounds and the existing stock tyre cylinders.
A model completely inside its block's cell box adds nothing. Unknown
wheels retain conservative box bounds. The neighbourhood search, voxel
read, intact deck check, ray budget, pivot, XML and preview stay unchanged.

**Reuse in Task 10a.** Compare intervals for individual truck and hangar
blocks in the planned poses. A gap on one axis rules out contact between
those boxes. An overlap is a candidate for a closer check. Ramps and
half blocks still occupy full cell boxes for this calculation. A live
model box can cover a protrusion. It cannot describe an opening, and
its data may be unavailable before spawning. Test simple shapes and
actual collision surfaces separately before recommending a fit warning.

**Evidence.** See `..\SY-Phase11-Work\Task10\Checkpoint` for both player
pins and `Hangar-B-Support.txt` for the diagnostic runs. `Smoke-Pin10G`
used the production scripts and a disposable copy of the second pin.
At ticks 30, 90, 240 and 600 after the command, automatic fixed matched
explicit fixed XML with 24 positions and 49 casts. Filling the empty
corner with a synthetic model in the detached snapshot restored the
terrain refusal at all four checks. The permanent Farm test also
projects a detached snapshot of the real truck at the recorded tilt.

`Smoke-Pin10H` repeated the check. The hangar supplied the contact.
A nearby wheelbarrow remained a second candidate, so automatic fixed
worked with the selected From while the survey withheld a unique ID.
`Smoke-Pin10F` had incorrectly required a unique ID as well. The repeat
checks permit withholding it and reject an incorrect ID.

**Verification.** Under `..\SY-Phase11-Work\Task10\Clearance`,
`Suite-20261216-023125` built without warnings or errors. Both editor
schemas matched and 3,758 unit tests passed. The first run
`2026-12-16T01:31:55.8707738Z` passed 39 game cases. The restart
`2026-12-16T01:35:13.1177522Z` reached 45 cumulative. The mixed
fixture still refused with two grid and three terrain contacts.
`CheckSuite1.txt` matched 202 core and 243 other hashes. All five
deliberate changes in `Regression-023234` failed their focused tests.
`CheckReplay1.txt` and `CheckReplay2.txt` match all 199 runtime
scripts to the isolated replays.

**Inclined deck check.** Astra reproduced a case with a 4 mm gap on
a continuous sloping deck. The occupied boxes were above the hit while
the broad box extended below it. Uphill terrain prevented horizontal
clearance. Preserve the original broad-box condition for trying the
deck plane. When the tighter height is nonnegative, recheck the broad
minimum only after horizontal clearance has failed. The permanent
test exercises the fallback on a real grid with a synthetic rolled
child and tilted gravity. An intact deck qualifies. A half block,
a damaged cube or a missing cell prevents this proof.

**Final recheck.** Astra passed the corrected fallback. In
`Suite-20261216-023837` the clean build, both schema checks, 3,758 unit
tests and 39 + 6 game cases passed. The run IDs were
`2026-12-16T01:39:10.3934563Z` and `2026-12-16T01:42:23.6343849Z`.
`CheckSuite2.txt` verifies all 445 hashes and the floor and truck
fixtures. `Smoke-Pin10I` repeated the four Hangar B checks with the
final 199 scripts. `CheckReplay3.txt` confirms identical fixed XML,
continued refusal with the artificial protrusion and no inferred
parent. Hendrik reported that the stock-client retest looked good in
`SY11 Preview Local` with `Clearance-02`. The client log
`SpaceEngineers_20261216_024428562.log` confirms the two hangar spawn
commands and the Rail Bridge command. The XML comparison above comes
from the automated replay. The Workshop item retains `Preview-02`.

**Cost.** The Release microbenchmark in `Task10\Clearance` used 250 timed
calls after warmup on the initial fix. With 509 synthetic blocks and 149 protruding models,
median height calculation took 18.4 µs, versus 21.4 µs previously. The broad
projection rose from 21.3 to 27.5 µs. Both projections ran without
allocating. Retaining individual model boxes increased median snapshot
construction from 6.2 to 12.1 µs and allocated about 24 KiB more in this
fixture. With a protrusion on every one of 8,192 blocks the additional
allocation reached 768 KiB. These timings exclude game lookups, physics
casts and voxel reads. All work remains on demand.

### Task 10 offline checkpoint

Hendrik completed the 22-step walkthrough in `SY11 Preview Local` on
2026-12-16. The hangar round trip and its clearance retest are above.
The installed `Clearance-02` core matched all 202 manifest entries.
These observations come from the player, with the mixed support
readings taken from the chat screenshot.

| Steps | Observed result |
| --- | --- |
| 1–2 | A truck spawned on terrain served as From. The wheelbarrow in its bed gave a fixed pin. The static hangar refused fixed without replacing the clipboard. Automatic measurement gave a ground pin with yaw. |
| 3 | Automatic measurement preserved the clipboard and requested a choice. Both manual modes worked with the same From. The survey found three terrain contacts, zero grid contacts and a possible nearby grid in 24 samples. Only the automated fixture demonstrated contacts on both surfaces. |
| 4–7 | Bridge and wagon in either order gave Measure only and preserved the clipboard. A wheel hit showed `Small Grid > Hopper Wagon`. The bridge box stayed put as the wagon moved. See the separate damage case below. |
| 8–10 | Duplicate wagon names were distinguishable. Replacing From removed Measured immediately. Clear removed both boxes and all measurement labels. |
| 11–15 | Full and light HUD retained the previews. Hidden HUD suppressed them. Third person, cockpit, camera and the second resolution were readable. These were view changes with an existing selection. |
| 16 | At about 200 m the label remained readable and the outline nearly vanished. The ordinary and lower edges use fixed 25 mm and 45 mm widths. No distance scaling was added. |
| 17–19 | Splitting From, adding a rotor with a head and merging two grids each invalidated From and removed the cyan outline. |
| 20 | Enabling signals, measuring and resetting signals preserved the previews. The disposable world returned to the default off setting. |
| 21–22 | The wheelbarrow showed both boxes and the Footprint override label. Reload cleared the previews and required a new From. |

The temporary footprint doubled the measured 2.5 × 1.5 × 2 m box on
each axis about the same bottom centre. Only the isolated example was
changed. The restored structures file matched the pre-test bytes
(`D17819C47AEC…`), passed the core XSD and retained the second truck pin.
See `..\SY-Phase11-Work\Task10\Checkpoint\Playtest.md` for the fixtures.

**Damaged wagon.** After parts fell off, the player saw “Mixed tracking”.
A split can remove the original grid from tracking while other connected
grids remain tracked. The exact split was not logged. Keep the refusal
so a prefab part cannot silently become an exportable live selection.
Commit `384fd85` explains partial tracking, suggests an intact copy and
gives separate advice for grids connected across different spawns. It
omits the entity ID. The Release build was clean and the freshly built
`bin\x64\Release\net48` test assembly passed 3,760 tests, including
both orders of partial tracking and the separate-spawn case. The
clearance suite and the offline session predate this wording. Only
`LivePiece.cs` differs among the 202 files in the local core manifest.

### Task 10 dedicated checkpoint

Hendrik completed all 16 steps with one stock client in `SY11 Checkpoint`
on 2026-12-16. Across `Remote-01` through `Remote-05`, server and client
matched all 201 core and 21 example files with no extras. The Workshop
build was `Preview-02`, which predates the local tilted clearance and
tracking message changes. Clipboard and HUD results are player observations.
See `..\SY-Phase11-Work\Task10\Checkpoint\Dedicated-results.md` and the
per-run hash reports one directory above it.

| Steps | Result |
| --- | --- |
| 1–2 | Joined with signals off. The director query preserved the clipboard. Setting the interval to zero produced one admin notice and a logged fallback to 60 ticks. |
| 3–6 | Signals switched live and reset to the original XML. Invalid input left both files untouched. After restart the interval was 120 and signals were on. A chat edit refused to overwrite the manual change to 180. Both files retained their hashes and timestamps. |
| 7–11 | Settings, diagnostics, content, errors and Farm pasted successfully. The settings report included all 32 fields. The error report used the controlled error run. |
| 12–13 | Fixed and ground pins pasted. Measured expired while From stayed. Switching signals off and on preserved previews and the clipboard. |
| 14–15 | From reported preview unavailable outside replication range and returned automatically. Reconnecting cleared the selection. A fixed request then required a new parent and preserved the clipboard. |
| 16 | The same account rejoined without admin access. The known error produced no admin notice. The server logged the refusal at 11:58:42. Hendrik saw no activation, report, preview or clipboard replacement. Both settings files retained their hashes and write times. |

After disconnect and save completion, Torch stopped and the active
configuration matched the original backup. The disposable world’s
settings matched the first clean file. The test backup was archived
outside world storage. Simultaneous observer privacy, independent host
and guest selections and client rendering cost remain unverified. Live
permission changes [passed](#phase-11-closing) with one player in Task 16.

### Task 10 milestone review

Astra passed the one-player milestone with no blockers. The hangar
truck occupies its own structure slot, so the round trip verifies the
[separate-slot export case](plans/2026-12-15-phase-11-task-8a-static-reference.md).
The bridge wagons belong to the bridge prefab and remained measurement
only. The earlier preview covered automatic ground on bare terrain.
The six support fixtures were not all confirmed again on the latest
stock-client build. Wheel clearance remains a Task 10a investigation.

Evidence is under `..\SY-Phase11-Work\Task10\Milestone`. The current
source, including the tracking messages, built without warnings or
errors. Both schemas matched and 3,760 unit tests passed.
`Suite-20261216-120508` passed 39 cases on the first start
(`2026-12-16T11:05:53.8513727Z`) and six more after reload
(`2026-12-16T11:09:11.4888666Z`). Astra checked the reports and
timestamped logs against the 202 core and 243 other file hashes.
In a separate copy, 267 focused tests passed. Restoring the previous
`LivePiece.cs` reproduced three expected failures. The tests passed
again with the reviewed version.

`Stock-client.txt` confirms registration with signals disabled, live
switches and reconnect. `Player-excerpts.txt` records the five server
runs. `Verified.txt` compares the two player packages with the tested
source and checks the ten download reports and Hangar B replay.

### Task 10 private alerts and clearer reports

The [feedback plan](plans/2026-12-16-phase-11-task-10-feedback.md)
covers the four changes requested during the dedicated walkthrough.

- A failed command starts with `ERROR` and a successful result with a
  caution starts with `WARNING`. The client draws a brief red or amber
  notice centered in the lower half of the viewport. Chat keeps the
  reason and remedy. If a setting saves but the live switch fails,
  the error reports both outcomes.
- Single-key queries and the clipboard lists share `SettingsService.Row`.
  It shows the running value first and compares both the startup source
  and value for changes due on reload. For example, setting a world
  override equal to the default can give `60 ticks (default, pending
  source world)`. Resetting it before reload clears that pending change.
- `/sy diag` and `/sy diagnostics` select the same private report. Help
  lists both on one line. The catalogue checks alias collisions along
  with canonical names.
- `/sy content` counts surviving members on the owning definition after
  extensions and validation. The game fixture checks five FarmAnchors
  entries and four Farm slots plus the anchor with the add-on loaded.
  The example alone has four entries and three slots plus the anchor.

**Delivery.** The server chooses severity from the command outcome.
Only the first packet of an ordinary reply carries the label. The
1,983-byte body budget includes the label. Neutral first rows that
look like a label receive an `Info` prefix. Host replies go directly
through the same acceptance check as received replies. The exact
unticketed refusal is labelled only after the pending-request check.

Measurements and reports use their own validated results. A failed
parent replacement reserves room for the previous-parent hint when
applicable. A missing preview in a successful reply gives one warning.
A later replication gap changes the preview label without renewing the
alert. An empty `/sy errors` uses the new ticketed `ReportPacket.Empty`
and leaves the clipboard unchanged. A successful report copy keeps
its ordinary paste reminder regardless of the report contents.

**Review fixes.** Astra identified two gaps in the first version.
An unticketed report denial now consumes the pending request and marks
the connection before presenting the message. A duplicate cannot
cancel a new request started during that callback. The alert also
reserves its measured rectangle for the current frame. The preview
details skip those rows and overlapping projected tags wait until
the space clears. Tests cover a non-admin callback, a new connection,
viewport offsets and alert expiry at 800 x 360, 1280 x 720 and 1920 x
1080. The drawing tests use simulated text sizes. A fresh Astra
review passed both fixes in `Feedback-02`.

**Offline checkpoint.** Hendrik passed seven checks in `SY11 Feedback Local`.
The first two used `Feedback-02`. The default signal query was neutral
and the external edit produced a red conflict refusal. Both left the
clipboard alone. The fixture added one XML comment. The original bytes
were restored before the next test.

Hendrik requested a lower position after seeing the conflict alert.
`Feedback-03` changes only `CommandClient.cs` in the package. Both
captions are now centered at 50% of viewport width and 75% of height.

- Setting `Director.MaxClustersPerArea` to zero gave the amber notice.
  It expired in about three seconds and preserved the clipboard.
- With EarthEasyStation selected, a red syntax error remained clear of
  From and the white reminder. The `/sy diag` report still pasted once.
- With signals on, the alert appeared on light HUD and expired while
  hidden. Returning to full HUD did not bring it back.
- The Signals group paste and single-key query agreed on
  `Signals.Enabled = true (world)`. After each setting reset the main
  file matched the original byte for byte.
- `/sy diagnostics` pasted once. The inventory showed four FarmAnchors
  entries and three Farm slots plus the anchor.

**Verification.** Evidence is under `..\SY-Phase11-Work\Task10\Feedback`.
The build and mod analyzer reported no warnings or errors. Both XSDs
matched. All 3,794 unit tests passed. `Suite-20261216-125712` passed
39 game cases on the first start (`2026-12-16T11:58:00.3741874Z`) and six
more on reload (`2026-12-16T12:01:21.8622531Z`). Both run IDs matched the
reports and the timestamped Keen log. All 203 core and 244 other
hashes matched `Review3`. All 203 core and 21 example files in the
offline installation matched the staged manifests. Astra passed the
position recheck, including the viewport offset, preview collision
tests and the comparison against the earlier position.

All ten deliberate regressions in `Regression3` failed the intended
tests. The placement check also failed against the earlier position.
`Cost3.txt` recorded zero managed allocation in 20,000 warmed draws
each for idle, error, warning and hidden HUD. It checked the caption
and reserved area with a viewport offset at four sizes up to 3440 x
1440. The harness used the actual draw methods with a simulated game
API. Actual client rendering cost remains unmeasured.
`Offline-checks.txt` records player observations separately from the
session and settings evidence in `Offline-final-log.txt`.

**Workshop.** Hendrik approved updating only the existing Unlisted
core test item `3856055120` with `Feedback-03`. The publisher checked
all 203 files against the suite manifest (`7463937AA420…`). Steam
reported the update at 2026-12-16 12:03:37 UTC and confirmed the
item ID, owner, app, title, mod tag and Unlisted visibility. See
`update-Feedback-130338.txt`, `verify-Feedback-130338.txt` and
`Feedback-03-published.txt`. The example and probe were unchanged.

**Dedicated checkpoint.** Hendrik passed all eight checks in
`SY11 Checkpoint`. The server and stock client downloaded the new
core during `Remote-06`. Both sides matched all 203 core files and
21 example files with no extras on both runs.

1. The default signal query gave a neutral answer and preserved the
   clipboard marker.
2. The external edit blocked a signal change. The red alert appeared,
   signals stayed off and the marker survived. The settings file was
   restored byte for byte before testing the warning.
3. Setting the area limit to zero raised the amber warning. Reset
   returned the main file to its original hash.
4. The red validation error left From visible and the white reminder
   readable. The `/sy diag` result pasted correctly.
5. With signals enabled the alert appeared on light HUD and expired
   while the HUD was hidden.
6. The query and pasted group both showed `Signals.Enabled = true
   (world)`. Reset restored the original settings.
7. `/sy diagnostics` and `/sy content` pasted correctly, including
   four FarmAnchors entries and one Farm anchor plus three slots.
8. For `Remote-07`, the same account rejoined without admin rights.
   The test instructions called for `/sy diag` first, then
   `/sy settings Signals.Enabled true`. The server logged one refusal
   at 13:15:08 without recording the command. Hendrik saw one refusal,
   no timeout, no signal change and no clipboard change. The main and
   backup files retained their hashes and timestamps.

The `Remote-06` and `Remote-07` results record player observations.
The corresponding server logs, hash reports and before/after records
are in the feedback evidence folder. The final save completed before
disconnect. The original dedicated configuration matched its backup
after shutdown. No Torch process or UDP listener on 27017 remained.
Astra passed the checkpoint recheck. The client startup log records
3440 x 1440. The earlier preview checkpoint covered a second resolution,
but a second in-game resolution for the new alerts remains unconfirmed.
Live rank changes [passed](#phase-11-closing) in Task 16. Privacy between
two players remains untested.

**Fable review.** Fable passed the checkpoint and reproduced one
ambiguity in the related setting shown below a single-key query.
While a new maximum distance was pending, the minimum distance query
showed the saved maximum without saying when it applied. The local
fix labels that value `Director.MaxSpawnDistance saved 9000 (world)`.
The maximum's own query still shows 10000 metres running until reload.
The same label applies to the related signal timer. Clipboard lists
continue to name only the related key.

`Related-before.txt` records the failing regression test.
`Related-after.txt` records all 42 chat settings tests passing, and
`Related-output.txt` shows both distance and timer pairs. The local
build passed 3,795 unit tests, both schema checks and all 45 game cases
in `Suite-20261216-132426` (39 on `2026-12-16T12:25:01.0324462Z`
and six on `2026-12-16T12:28:18.1016899Z`). Only `SettingsService.cs`
differs in the core from the player-tested `Feedback-03` package.
The label change has automated coverage only.

### Task 10a wheel clearance and fixed pins

[Results, limitations and reproduction](plans/2026-12-16-phase-11-task-10a-results.md)
for the [approved investigation](plans/2026-12-16-phase-11-task-10a-wheel-clearance.md)
at `f993be3`. Task 10b implements the follow-up pivot decision.
The first recommendation for authors is to save and measure
without moving the parked vehicle between those steps.

Hendrik's two ordinary parking passes gave matching chassis poses when
used with their own blueprints. Pairing those pins with the earlier
parked blueprint placed the chassis 227 and 263 mm lower. A deliberate
contrast gave 280 mm lower and the opposite pairing 280 mm higher.
All 69 stock matrix replays settled without loss or damage. On settled
copies the tracked frame reproduced the chassis, while the live frame
could shift a later spawn by up to 318 mm. A matching `as` key kept
the live geometry. Suspension can still change tyre height independently.
On a separate tracked replay the chassis position was accurate but one
tyre started about 41 mm into the deck. All three repeats showed a
marginal jump of 58 mm with 13 airborne steps and no reported damage.
Astra identified this case in the repeat-pin traces. The report
separates it from the original 69 runs. A fresh Astra recheck confirmed
the correction and passed the results.

Keep automatic support, frame comparison and physical fit separate.
Cell and model bounds overlapped the hangar floor on a parked truck.
Do not warn or reject a pin on that evidence alone. Any new frame
advisory needs a reliable chassis match and a plan of its own.

**Unmodified baseline.** Clean solution build, zero warnings and errors,
both schema checks and 3,795 unit tests passed. `Suite-20261216-150035`
recorded 39 game cases on `2026-12-16T14:01:31.7996351Z` and six more
on `2026-12-16T14:05:00.9867998Z`. The two reports, matching Keen
excerpts and output agree. `Verify.py Suite-20261216-150035 Base`
checked 203 runtime and 244 other files against the snapshot.

### Task 10b wheel roll and placement

[Plan](plans/2026-12-16-phase-11-task-10b-wheel-roll.md) at `e4c2b64`.
Compare with `18e4dc7`. Local evidence is under
`..\SY-Phase11-Work\Task10b`. Keep the stock files and private logs
outside the repository.

**Geometry.** In the scratch sweep the zero-roll square changed its
projected half-width by 0.414 radii at the vertical-axle fallback.
The cylinder was continuous there. In 1,000 random directions the
analytic extent agreed with a 4,096-point unit rim within 0.0000003.
See `Run/geometry.py`. The cylinder only changes the default pivot.
The eight corners of every surviving block still contribute to the
measured and per-grid boxes. See the [author guidance](Content-XML.md#measure-a-wheeled-vehicle).

An independent scratch check used Fable's 4,000 seeded assemblies
with randomly oriented gear, connectors and four wheel grids. It
projected the two radial basis vectors in chassis coordinates and
compared the resulting pivot with the production transform. The
largest discrepancy was under 0.000001 mm. After `PieceStand.At` on
flat terrain, the lowest transformed cell corner was within 0.00003 mm
of the surface in every case. See `Base/projects/ScrapyardUnitTests/Authoring/Oracle.cs`
and `Run/OracleResult.txt`.

**Gravity and ground.** The survey still reads live geometry. Its
gravity query undoes the entire pivot shift in world axes. Current
ground pins instead undo the signed box lift for each pose, before
the planet lookup and projection. Known standing maps retain their own
lifts. On 10° and 25° test planes a 0° versus 45° mismatch on one
small 3×3 rover still moved the replay 55 and 145 mm along the slope.
The large 3×3 moved 274 and 724 mm. Reversing the angles or switching
roles reversed the direction. The unit tests check both directions,
the XML round trip and the matched case.

**Survey comparison.** `Run/Survey.cs` used the same synthetic solids
and rays on both builds. `Run/Compare.py` checked 270 cases including
belly, gear, connector, wingtip, airborne and custom wheels, side and
roof poses, and mixed surfaces. Both builds returned 82 floor, 82
terrain and 106 uncertain results. Contact and cast counts, supporting
grid evidence, modes and refusals matched. A second comparison
used 270 tracked groups, including vertical pivots and footprint
overrides. The outcomes again matched and both comparisons kept the
gravity query within 0.001 mm. See `Run/CompareTracked.py` and
`Run/TrackedDiff.txt`. Both probes used constant gravity, fixed nearby
surfaces and no `RoundWheels` entries. Gear, connector, wingtip, side
and roof scenes were synthetic in Task 10b. Fable separately compared
1,500 support envelopes, including cases with round wheels. The outputs
were identical across builds. These checks do not establish a general
success rate.

**Scope of the game trials.** All 249 counted spawns used fixed pins.
They comprised 69 saved rover, 24 repeat, 54 raised, 72 low-floor and
30 tilted placements. The separate `ModsB` trial exported 20 ground
pins without spawning them. Evidence for the ground correction comes
from the planner and geometry tests. Physical replay on slopes remains
open.

**Saved rover.** `Service.py` rebuilt the groups from the private block
lists, recorded world transforms and hubs. Running the previous service
reproduced all five recorded pins exactly, including the automatic
repeat. The changed service regenerated the fixed pins. The original
23 combinations ran three times each on the isolated dev server in
`AuthorB` through `AuthorD`. All 69 settled with five linked grids,
49 blocks, no reported damage or deformation and the correct unique
support grid. Planning and arrival agreed with the independent
prediction within 0.002 mm. See `Run/stockCheck.txt`, `Expected.csv`
and `Replays.csv`.

| Earlier parked file paired with | Previous chassis height error | Fresh pin |
| --- | ---: | ---: |
| First drive | −227.2 mm | +7.1 mm |
| Second drive | −263.4 mm | −3.5 mm |
| Last stop | −280.1 mm | +6.5 mm |

The three roll-only edits displaced the chassis by less than 0.001 mm.
Changing hub positions still mattered. The opposite file pairings
were also within 8 mm. Reusing the old XML with the changed pivot
would move the four matched chassis by 15–312 mm in 3D
(`Upgrade.csv`, calculated before physics). Remeasure existing pins.

**Repeat pins and suspension.** `ComboB` through `ComboD` replayed
the four settled poses with a tracked child and again with a live
child. All 12 tracked replays kept chassis error below 0.001 mm.
The 12 live replays gave errors of 6.4, 7.0, 16.5 and 6.5 mm across
the four poses, each repeated three times. A matching
`as` key kept the live result. No wheels were lost and no damage or
deformation was reported.

The second drive still matters. With tracking, the initial cylinder
overlap was 41.6 mm and the chassis rose 58.34 mm. With live geometry
the overlap was 25.1 mm and the rise was 57.60 mm. Clearance exceeded
10 mm for 13 and 15 steps respectively. Both repeated three times.
Only the tracked result cleared the old jump threshold of 57.70 mm
(47.70 mm matched rise plus 10 mm). The live case is very close.
Allow for suspension movement even with a good pin. These are geometric
clearance estimates from the poses. See `Again.csv` and
`Run/AirComboB.txt`.

**Other decks.** `AxC–E` and `AxH–J` covered 54 raised spawns on
small 3×3, small 5×5 and large 3×3 suspension wheels. The absolute
initial hub gap against the nominal radius was at most 0.004 mm.
The roll mismatch no longer caused the 311, 518 or 1,553 mm initial
errors. Rebound still depended on the saved roll. With large 3×3
wheels at 45° on raised decks, the chassis rose about 455 mm from
its low point, as in the previous matched control.

`LowD–F`, `HalfD–F` and `CrossA–C` covered 72 low-floor placements
on full and half armour. At 45° the largest chassis rises in `low.csv`
were 363 mm with small 5×5 wheels and 507 mm with large 3×3 wheels.
Both matched the Task 10a maxima to 0.01 mm. The 30 tilted placements in
`ComboB–D` included steering, belly and off-road controls. All 156
settled with their wheels and no reported damage. At tick 600 the
small rigs correctly identified their decks in all 90 raised and low
cases. The 36 large rigs still required an explicit mode, consistent
with Task 10a's terrain search limit.

**Definition check.** `ModsB` compared both adapters on a stock top,
a stock ID redefined by the test mod, a new 3×1×3 top and a new 5×1×3
top. All 40 live wheels had the expected types and sizes. Only the
four untouched stock wheels qualified for round terrain exclusion.
Ten 0°/45° fixed pairs agreed within 0.001 mm. The planned chassis
positions matched stock and all 20 current ground calls returned XML
using the planet lookup. The largest chassis rise in this separate
trial was 205 mm. Restoring a base-game restriction in `Gate`
reintroduced a 311 mm chassis shift for the overridden 45° case.
See `Run/Adapters.txt`. These custom definitions test identification
and geometry. They do not establish collision shapes for other mods.

**Expected content.** The Combine Harvester's off-road wheel on
grid 2 raises the default pivot 1.040 mm. Projecting its two radial
axes onto piece Up gives absolute components 0.99999884 and 0.00138711.
Multiplying their sum minus their Euclidean length by 750 mm gives
1.0396 mm. Only its Y values changed in the expected measures, by
1 or 2 mm after rounding. `Smoke-Dump` recorded the new values.
No shipped prefab or author XML changed. The previous and new suites
passed the same cluster plan and pin export checks. Both logged the
same planet offset error of 0.000635228 m.

**Verification.** Exclude the early `AxB` calibration with a stale
expected rig count and `ModsA` with a missing fixture icon and stubbed
ground lookup. `AxB2` and `ModsB` replaced them. `RunCases.ps1`
reuses the corresponding Task 10a observer sources. The trial mods
use private tracing hooks. `Checks.py stock raised low combo hashes`
scores the 21 replay logs and lists source differences. The matching
input files, XML, scripts and logs stay in the local evidence folder.
All 15 deliberate regressions failed targeted tests in a scratch copy.
The restored authoring set passed 316 tests. See `Run/BreakFinal.txt`.
Fable's independent probe and before-and-after results are preserved
in `FableResultReview`. Across 3,000 synthetic fixed-pin round trips
the worst position error fell from 4,784 mm to 0.003 mm.

Clean build with zero warnings and errors, both schema checks and
3,836 unit tests passed. `Suite-20261216-182755` recorded 39 cases
on `2026-12-16T17:28:28.4488002Z` and 45 cumulative on
`2026-12-16T17:31:44.9785679Z`. The output, run reports, Keen excerpts
and manifests cover 204 runtime files and 246 other files. Torch
stopped. No player session or Workshop update was needed.

### Task 11 single measurements with helper blocks

[Phase scope](plans/2026-12-14-phase-11-authoring-and-settings.md#task-11--single-measurements-with-helper-blocks)
and [author workflow](Content-XML.md#measure-an-original-build).
Hendrik retired the batch prototype after the original plan commit
`0012311`. The client retains one parent and copies one eligible pin per
measurement. The author supplies the slot reference. The command set,
help and clipboard permissions are unchanged from Task 10b.

For a live `as` in either role, determine orientation on the original
group. Pass the structure's removal rules through `BlockRemoval.For`
before calculating the pivot and bounds. Read the stored name of a block
that a rule asks for from its builder with `copy = false`, see [which
blocks](#which-terminal-blocks-a-pick-copies). In the installed game,
`MyTerminalBlock` provides the saved custom name on either path.
`MyProjectorBase` clones and remaps loaded projections during a copy.
The ordinary read avoids that work. Keep the physical support survey
on the original blocks. Only an automatic child survey after virtual
removal needs a second measurement for the original gravity point.
Tracked pieces continue to use the stored prefab frame.

Parent selection can suggest an explicit definition after an exact unique
match on the main grid name, including qualified IDs and prefab names.
Chat offers a command only if the parser reads back the exact ID.
For unrepresentable quoting it recommends a tracked copy.
The suggestion compares two views of the same grid directly, even
when filtering changes the block count. The comparison with a separate
saved prefab checks grid size, block count and local bounds first.
These checks flag differences but cannot prove identity. The two
roles carry warnings and comparison data over measurement protocol 5.
The host still uses direct calls. A recoverable oversized child reply
keeps the verified parent available for retry.

The comparison allows 20 mm for pivot and lift differences. Task 10b
saw up to 16.5 mm of movement in matched live rover trials. This is
a warning threshold. The measurement retains full precision.
[Task 16](#phase-11-task-16--measure-clipboard-precision) can shorten
the XML copied to the clipboard.
A fixed result ignores lift on both sides, including automatic fixed.
A later ground measurement refreshes both frames. A static flag by
itself does not trigger a suggestion. Skip suggestions over 1,024 UTF-8 bytes.
A control conflict now tells the author to set Up and Forward.

**Evidence.** Under `..\SY-Phase11-Work\Task11`, `Single3` matches
`Suite-20261216-234517` across 205 runtime files and 248 other files.
Clean build, both schema checks and 3,863 unit tests passed.
The game reports give 39 cases on `2026-12-16T22:46:20.6603691Z`
and 45 cumulative on `2026-12-16T22:50:15.8474566Z`. The Keen excerpts
show 39 and 6 passes. The dev server stopped.

- The original Water Tower #01, Feed Trough and Hangar #01 each
  showed 1.25 m horizontal displacement with a plain live frame.
  Naming the definition with `as` reproduced the processed main grid
  pose within rounding error. Already stripped Tower and Trough inputs
  also went through the comparison. A named landing gear stayed locked
  while its block was excluded from placement.
- Four single measurements were inserted into test slots and reloaded
  on a flat Farm. The plain Fence #01 pin reproduced the quarter-turn
  error. The keyed fence, tower and trough were within 0.001 mm of
  their intended horizontal grid positions and matched the planned
  heading. This checks planning, not the physics after spawning.
  Rail Bridge without the loose groups still differed by 0.298 m
  and reported four groups.
- Ten picks of a small grid with 144 named magnetic plates and 169
  armour blocks recovered all 144 names. Median time was 0.351 ms,
  maximum 0.565 ms on the dev server. The timer covered the ray and
  group snapshot. No loaded projector or full command was timed.
- The six-wheel cart measured with `fixed as` against the Wheelbarrow
  definition returned a pin and a mismatch warning. Matched rover
  spin and suspension comparisons used synthetic unit fixtures.
- Fourteen deliberate changes in `MutateSingle3.py` failed targeted tests.
  They covered removals, gravity, From advice, ambiguity, orientation,
  cockpit warnings, preserving From on an oversized result and quoting
  IDs in chat. The additional checks cover lift on fixed pins, automatic
  From advice, suspension travel, the orientation instruction, static
  flags and long IDs. All 184 selection tests passed after restoring
  the code.

Stock-client checks remain deferred. The old batch prototype is
archived outside the checkout. Its player checklist no longer applies.

## Phase 11 Task 12 — SY Authoring Tool

### Install the SY Authoring Tool

The meter ships in [ScrapyardCore](../mods/ScrapyardCore). For local
play, copy that whole folder under `%AppData%\SpaceEngineers\Mods`
or run [Link-Mods.ps1](../tools/Link-Mods.ps1) from a checkout.
Enable one copy of the core in the world with the desired content
mods. The meter needs no extra HUD mod, probe or world setting. Keep
the core version consistent on server and clients. As of 18 December
2026 the Unlisted Workshop test core contains build 16. The following
HUD changes are local and require a new package for dedicated testing.

Keep `Data/Authoring/SYAuthoringTool.sbc`, `Models/SYMeter.mwm` and
all four `Textures/SYMeter*.dds` files at their original paths.
A missing icon or pale model warrants checking the copied textures
and restarting the client after an asset change. Sources and the
[asset builder](../tools/AuthoringTool/Build.ps1) stay outside the mod.
The automated world loads `ScrapyardTests` in place of the core.
The link script supplies those same asset directories, scripts and
placeholder prefabs to that test mod.

Use [the meter guide](Content-XML.md#use-the-sy-authoring-tool)
to equip and measure. In Creative the toolbar can supply the tool
without a physical item. Keep the physical and hand subtypes identical
and lower-case for the grip and saved shortcut. The public definition
lets the game restore slots during load. During play each non-admin
client hides it from G. Reopen G after a role change. Neither a saved
shortcut nor a transferred meter grants permission.

### Task 12 meter checks

On 17 December 2026 the final build 16 run passed 4,004 units and
45 Torch cases on 01_211_019. The game test used real grids with injected input,
camera and clipboard callbacks. Before selecting From, aiming at a
child on a grid deck and clicking produced no measurement. After
selecting From, Auto, Fixed and Ground agreed with the expected XML
through both the direct host and simulated guest paths.

A separate scratch run used small synthetic grids. From and Auto
requests took 97 and 105 bytes. The fixture replies took 298 and
614 bytes. Nine simultaneous guests filled eight queue slots and
received one immediate reply. Eight ticks drained the queue one
pick at a time. Across 250 warmed host selections the median was
0.015 ms and the 95th percentile 0.017 ms in that fixture.

In the build 16 trial over 100,000 simulated idle client ticks with a retained parent,
two cached layouts performed one font sample each per tick. The
test recorded zero managed bytes allocated on that thread and no
picks, support casts, packets or copies. It excluded game adapters,
the server sweep and rendering. From the two- and eight-row limits,
`HudPanel.Draw` submits at most 20 text calls and 20 rectangles across
both panels per frame, including the ruler, accents and expiry line.
This bound excludes world previews and alerts. See the [Phase 11 handoff](plans/2026-12-15-phase-11-handoff.md#task-16-results)
for the subsequent offline and dedicated player results. Actual rendering
cost remains open.

### Task 12 follow-up — Stable measurement details

The [HUD plan](plans/2026-12-18-phase-11-task-12-stable-hud.md) keeps
selection details in the upper right even when the author puts the
meter away. `MeasureLayout` measures the strip to position the details.
Only the equipped meter displays controls. The eight detail rows keep
their own bounds and the timer bar follows the original 1,200-tick
deadline. A separate two-row footer shows red errors for 300 ticks
and green copy confirmations for 180 ticks. It can disappear without changing
the position of the bar or the rows above it.

`ToolControls` holds the failure code and action. The caption comes
from local text. A new measurement, loss of eligibility or unequip
clears the feedback. Chat alerts have an independent lifetime.
If an error needs the strip's space, the controls yield to it and
input disarms. An unavailable display cancels pending handheld copies.
After a temporary layout failure the original deadline still applies.
When the panel cannot draw, ordinary preview labels can still appear
on an eligible HUD. Missing-grid notices and projected tags use the
rectangles actually drawn.

Build 17 passed 4,185 unit tests and 45 Torch cases on 18 December 2026.
All 22 captions fit the installed White font metrics at 1080p and
1440p. A scratch copy used simulated game interfaces for display,
input and recovery checks. After trying build 17, Hendrik asked for
five seconds to read errors. Build 18 changed only that timer at
runtime and passed the same suite. Hendrik confirmed the new timing.
See the [handoff](plans/2026-12-21-phase-11-handoff-archive.md#build-18-hud-check)
for the run IDs and outstanding visual checks.

### Task 12 follow-up — Parent wording

Build 19 uses **Parent** in the details panel, **[P] Parent** on
the grid and `/sy measure parent [as <structure>]` in chat. The
[plan](plans/2026-12-18-phase-11-task-12-parent.md) changes the
catalogue keyword. The parser and wire action are unchanged. The
former selector has no alias. Quote a structure named `"parent"`.

The White font renders `[LMB] Set parent` slightly wider than
`[LMB] Pick child`. Reserving the wider label keeps the right-click
shortcut aligned across modes. The full placement shortcut fits at
1920 × 1080 and 3440 × 1440 at 100% scale. See the
[build 19 checks](plans/2026-12-21-phase-11-handoff-archive.md#build-19-parent-checks).

### Task 12 follow-up — Muted steel HUD

Build 20 applies the [muted steel palette](plans/2026-12-18-phase-11-task-12-muted-steel.md)
to the meter's upper-right controls, details and feedback. `MeterColours`
defines panel colors. `OverlayColours` keeps the bright text drawn
directly over the world for projected labels and typed command alerts.
The 3D outlines retain their original colors.

Each `PanelLayout` row defaults its left bar to the label color.
The heading and placement rows override it with gray so the text
stays off-white. The timer follows Measured. Both lines of a wrapped
error use the same red, including in the compact fallback.
See the [build 20 checks](plans/2026-12-21-phase-11-handoff-archive.md#build-20-muted-steel-checks)
for the comparison with build 19.

## Phase 11 Task 13 — Ground contact

The [4c checkpoint](plans/2026-12-21-phase-11-handoff-archive.md#step-4c-evidence)
records the tested controls, clipboard and native paste behaviour on
the local build. The [4d results](plans/2026-12-21-phase-11-handoff-archive.md#step-4d-evidence)
cover the following physics ticks, drawing and survey recovery.
The [Task 13 plan](plans/2026-12-18-phase-11-task-13-ground-contact.md#decision-after-the-multiplayer-probe)
explains when the client can adjust locally and when the server must
handle adjustments. Copy always requires a fresh server check.

### Step 1. Predict placement and observe wheels

The full planner and the inspection share the same two passes over the
terrain. The first records the surface and fits a plane. The second
finds extrema along the normal. Each pass can resume on the next tick.
The planner still finishes a spot synchronously. Its quick look uses
the four corners and centre. Only an inspection records points for
drawing. The 64 slots include the corners, the pivot if inside the
footprint, and the controlling low and high points. Extra small-grid
checks reuse the buffer and report a buried grid separately.

A tracked inspection keeps the loaded piece, footprint, limits and
burial. A paste uses its mechanical group, the world burial setting and
the default terrain limits. The local map uses the effective bottom
pivot and projected heading. The trial leaves the loaded definition
intact. Its height map ignores deck surfaces and voxel edits.

Wheel readings are independent of placement. Each confirmed point is
the first external ray hit, verified from another direction. The
physics query identifies a grid, so only a tyre alone on its grid can
own a marker. On a slope, the hub can sit above the ground while
the tread rests on it. A confirmed tread contact takes precedence.
Report a gap only when every required probe confirms clearance.
A miss, a skipped retry or a conflicting reading leaves the gap
unknown. Use the smallest confirmed clearance above the resting
position. Subtract the 0.05 m resting offset on terrain. A probe
0.01 m above its resting position therefore reads 0.01 m on either
surface. On a cross slope the opposite edge of the tread can still
touch uphill of the probes. Describe the result as a gap at the
probes. Measure keeps its raw distances for classification and logs.

The survey checks up to eight wheels within 24 columns and 72 casts.
Measure still refuses builds with more than eight wheels.

### Step 4d. World drawing and movement

The client projects the current and predicted bottoms using the
effective box minimum Y and the two piece transforms. It clips lines
to the viewport and around the actual alert, strip and details
rectangles. The signed extrema use the fit’s selected sample indices.
Leaders terminate at observed support points. The draw path reads
neither terrain nor physics. Losing support retires the affected marks
and invalidates the panel’s cached hit count. Recovering a revision
without its survey clears all marks until the next live survey.

Both outlines use screen sprites. Buried edges remain visible through
terrain and edges with one endpoint behind the camera disappear.
[Step 4e](plans/2026-12-18-phase-11-task-13-ground-contact.md#4e-depth-and-alignment)
covers depth and clipping. The optional motion trace keeps the first
failure’s member, reason, value and limit together across updates.

After the controlled turn on tick 456, both observers rejected the
live dirt rover on tick 457. Its reference grid turned at 0.02144 rad/s,
over the 0.01 rad/s limit. The earlier failure log alone cannot prove
its cause. No tolerance changed. A tracked rover keeps its authored
bounds. A live paste can exceed the 2 cm corner limit at intermediate
wheel angles even when the hub remains fixed.

In the separate deck test, the chassis had its horizontal and angular
velocity reset each tick, with vertical travel free. One wheel received
4 rad/s about its axle before each physics step. All 120 observations
showed rotation, deck contact and slip. The chassis moved 57 mm and
the driven hub 30 mm by the final sample. Treat this as loaded motion.
The fixed-hub comparison comes from controlled poses.

### Step 4e. Ground depth and alignment

The client collects local cell bounds during the motion reads that
validate a new binding. Each member contributes all eight corners in
the original piece frame. Missing bounds suppress the outlines.
A retained motion anchor keeps the grey frame through verified Copy.
The shift uses the current reply’s effective box in its live and
predicted poses, projected onto the stored terrain up vector.

Clip to the positive near plane before projection. Cut around the
actual HUD panels with three pixels of clearance. Convert each screen
fraction back to a world fraction using both endpoint depths. The
client submits a tapered WhiteDot quad for each surviving interval
and draws a faint dashed projection over the scene. The grey box
and dashes are two pixels wide. The amber bottom is three pixels
wide and the cyan guides one. Dashes also cross the visible part
of an edge. Hendrik accepted the wider lines in the stock client.
See the [4e evidence](plans/2026-12-21-phase-11-handoff-archive.md#step-4e-evidence)
for the comparison with 4d and the scope of each test run.

At most 20 edges can each leave four intervals after three panel cuts.
That bounds the outline at 80 quads plus up to 32 dash sprites per
interval on the 16 non-guide edges. The markers and captions use
the existing budgets. Guides require all four bottom corners to
agree horizontally within 2 cm. This does not change selection.

### Step 4f. Parked rover observation

The private diagnostic copy retained independent client and server
motion anchors after the real selection failed. Each observer checked
every applicable motion limit on every update. Only a real planner
run could supply a site or slope comparison. No observer could issue
an action or restore a lost selection.

In [seven parked trials](plans/2026-12-21-phase-11-handoff-archive.md#step-4f-player-trials)
the proposed angular and axle allowances kept the same three trials
as the current checks. In [five movement trials](plans/2026-12-21-phase-11-handoff-archive.md#step-4f-movement-trials)
each live selection was already stale before the manoeuvre. Chassis
translation alone cannot explain the losses. The current limits,
latched invalidation and fresh server Copy remain unchanged.

### Host timing to usable Ground display

Hendrik ran the separate offline timing copy on EarthEasyStation on
20 December. After one live pick it injected input and used a simulated
clipboard. C adjusts locally. B omits the fit and adjusts on the server.
The queued case held each server request for 21 updates. The client
used the normal HUD and world drawing. Time ends at successful draw
submission. It excludes scanout and system clipboard latency. See
`../SY-Phase11-Work/Task13/Step4/Step4d/Host.md` for scope and evidence.

Each row covers 30 trials. Entries show median, 95th percentile and
worst, or a single value when all three agree. Updates count from the
update consuming the input. The frame column measures the largest draw
interval seen during each trial. Calls count Ground service work.
Bytes count the encoded direct reply. The guest probe score is unchanged.

| Mode | Queue | Action | Updates | Milliseconds | Calls | Reply bytes | Worst frame interval (ms) | Draws |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| C | idle | Inspect | 4 | 72.337/74.336/74.411 | 893 | 1433 | 22.391/23.061/23.111 | 5 |
| C | idle | Adjust | 0 | 1.324/1.524/4.197 | 0 | 0 | 16.702/17.01/19.636 | 1 |
| C | idle | Copy | 4 | 72.443/74.231/75.666 | 893 | 1449 | 21.796/22.958/24.38 | 5 |
| C | queued | Inspect | 25 | 422.372/424.251/425.701 | 893 | 1433 | 21.422/23.707/24.401 | 26 |
| C | queued | Adjust | 0 | 1.313/1.469/1.494 | 0 | 0 | 16.691/16.956/16.979 | 1 |
| C | queued | Copy | 25 | 422.468/424.036/424.447 | 893 | 1449 | 21.83/23.856/23.968 | 26 |
| B | idle | Inspect | 4 | 72.357/75.782/76.117 | 893 | 1431 | 21.772/24.483/24.796 | 5 |
| B | idle | Adjust | 2 | 39.076/40.863/40.978 | 0 | 1447 | 20.866/22.904/24.001 | 3 |
| B | idle | Copy | 4 | 72.42/74.012/74.128 | 893 | 1447 | 21.677/23.485/23.753 | 5 |
| B | queued | Inspect | 25 | 422.389/424.061/424.143 | 893 | 1431 | 22.359/23.565/24.276 | 26 |
| B | queued | Adjust | 23 | 389.027/390.951/392.184 | 0 | 1447 | 20.98/22.862/22.923 | 24 |
| B | queued | Copy | 25 | 422.453/424.736/424.752 | 893 | 1447 | 21.44/23.31/23.473 | 26 |

## Phase 11 Task 14 — Loot rule authoring

See [Check loot rules](Content-XML.md#check-loot-rules) for the controls
and examples. The [plan](plans/2026-12-20-phase-11-task-14-loot-authoring.md)
and [controls amendment](plans/2026-12-21-phase-11-task-14-loot-controls.md)
landed in `f3b4a59` and `16a1a17`. Steps 1–4 landed in `4ff0d61`,
`25d47bf`, `f926d9a` and `e5a156a`.

### Selector and scope

`LootRead` uses the server ray and exact cell check. It preflights
`BlocksCount` and the grid bounds before enumeration. It avoids the
full measurement snapshot because terminal block builders can include
inventory contents. The picker reuses the aimed grid’s block listing.
An armour hit can identify a piece for a scan. Its slim block must
still be the same object at the minimum cell when the server replies.

Inspect requires a live inventory block. Before copying, the client
checks the grid, minimum cell, block entity and definition again,
including on the host. A newer copy intent, lost access or loss of
handheld focus can revoke permission. `LootSelector` strips the builder
prefix, validates the selector and escapes XML attributes. Only a
known empty subtype becomes a wildcard. A missing read or a fragment
over 3,840 UTF-8 bytes fails. The clipboard helper returns no success
flag. Only a paste verifies delivery.

`LootScope` resolves a piece through the cluster table and
`ValueResolver.LootFor`. It includes tracked split parts in queue
order, watches excluded grids and checks both saved and live claims.
An ownership event can fire during the owner read itself. Recheck
eligibility before publishing. An NPC transfer that leaves eligibility
unchanged can keep the scan. Reject pieces still spawning and groups
that cross a piece boundary. A paste uses only the aimed mechanical
group and a loaded set, without processing or claim exclusions.

`LootEligibility` supplies the same type and subtype comparison to
`LootRoll` and `LootTally`. The tally evaluates each rule independently
on the original candidates. A block counts once per matching rule,
even with several selectors or inventories. Keep original rule numbers
across validation gaps. The roll can still give a later rule a block
skipped by an earlier one. Sampling the cluster’s pending flag at
publication neither advances the queue nor establishes a fill.

### Work limits and private delivery

`LootServer` shares the authoring pick throttle with Measure and Ground.
It rotates through one job per update. Collection can start matching
immediately. A separate turn verifies the hit and candidates before
publication. The following limits apply to authoring.

| Resource | Limit |
| --- | --- |
| Inspect | Aimed grid only, 8,192 blocks and 1,000,000 bounding-box cells |
| Scan | Same aggregate limits over up to 64 grids |
| Preview set | 256 rules and 4,096 selectors |
| Matching | 65,536 comparisons per job, 4,096 per update. Charge all selectors for each distinct candidate definition, even on a short circuit |
| Server | Eight active jobs with a 300-update deadline and eight retained scans |
| Retained checks | 64 grids per update and up to eight candidate identities per scan per update |
| Delivery | 4,096 bytes per packet, up to eight rule rows and 48 markers |

Both direct host and guest use the private report protocol. Correlate
replies with the connection and request ticket. Keep totals, aimed
matches, scope and warnings even when optional rows and markers must
be omitted. Fail if mandatory data cannot fit. Prioritize the aimed
candidate, then overlaps, then other blocks in candidate order.
`LootBinding` checks local identities and updates marker positions
with grid motion. Block events invalidate watches. The rotating
identity check can take 1,024 updates to catch a silent change on a
full target. Inventory deposits and withdrawals do not invalidate it.

### Picker and retained results

Wheel requests use separate tickets. The client combines steps while
one request is outstanding and spaces sends by six updates. The
server accepts one per peer per four updates. A request times out
after 180 client updates. Keep the last drawn key as a label and
show loading after 15 updates. A fresh click requires the final
choice to have been drawn. The wheel supplies a paste-only key.
Reusing a key without scrolling requires the same live server watch,
connection and group. Typed paste scans always require a name.

The client sends a watch pulse every 300 updates. Confirmation renews
the 1,200-update contact timeout without rescanning. Drawing the result
resets a separate 3,600-update hidden timer. Showing only the picker
does not. Spectator mode can suspend the picker while the old result
is visible. Drawing, marker checks and the hidden timer use the same
visibility test. Expiring an old scan leaves a newer choice intact.
Explicit Clear cancels both. Handheld feedback stays on the HUD and
typed messages stay in private chat, even for delayed replies.

### Task 14 evidence

The scratch records under `..\SY-Phase11-Work\Task14` distinguish
simulations from game checks. Step 1 compared 500 generated cases
with the old roll and an independent tally. Step 2 compared queue
calls across 256 seeds with and without preview work. Step 3’s
eight simulated guests finished in 136 updates at the comparison
limit. That test used fake reads and excludes native group discovery,
network transit and drawing.

The [final run](plans/2026-12-21-phase-11-handoff-archive.md#task-14-evidence)
passed both schemas, 4,986 unit tests and 46 isolated game checks.
The game verified wheel reselection, rescanning without chat, watch
renewal and invalidation on edit. Nine deliberate regressions failed
their targeted tests. All 1,617 focused tests passed after restoration.
Hendrik reported an overall pass on **SY11 Loot Feedback Local**.
There is no separate result for each checklist item or resolution.
Independent guest privacy, replication, access changes, reconnect
and rapid scrolling on a slow server remain [open](Handoff.md#open-player-checks).
Access changes of a single player [passed](#phase-11-closing) in Task 16.

## Phase 11 review fixes

The [review plan](plans/2026-12-21-phase-11-review-fixes.md) landed
in `980407b` and the code and tests in `3921e89`.

### Clipboard and access checks

A delayed report could finish between a handheld click and the next
simulation update. `CommandChat.BindAuthoring` now gives Measure and
Ground a callback to retire older report and Loot copies when they
accept a copy click. Measure checks the next update against the pick
cooldown before cancelling. Ground uses the displayed action so
Refresh preserves a report. A later copy request can supersede the
click during access, focus or camera callbacks. `ReportClient`
rechecks the pending request after the admin callback before
handling a ticketed reply.

Typed Ground Copy shows the exact attribute and **Sent to clipboard.
Paste to verify.** The helper does not confirm the OS contents.
The handheld confirmation remains on the HUD.

Command refusal and report access checks share `AuthoringRevocation`.
It attempts cleanup for Loot, Ground and Measure in order for the
affected player, even if a service or its error handler throws.
Tests injected failures and repeated cleanup. Live role changes of a
single player [passed](#phase-11-closing) in Task 16. Those with a second
player remain a [player check](Handoff.md#open-player-checks).

### Review fix evidence

The final run is under `..\SY-Phase11-Work\ReviewFixes-980407b\Spacing`.
See `verified.log` and `Suite-20261221-110822`. Both schemas and
5,015 unit tests passed. The first run `2026-12-21T10:08:59.5129133Z`
ended with `NEXT passed=40 failed=0`. Reload
`2026-12-21T10:12:24.6247293Z` ended with `DONE passed=46 failed=0`
and `RESULT: passed`. Keen logged the corrected replies for missing
ID 999999 and ended ID 4 at 11:11:27.6049 and 11:11:28.1051.
Keen recorded no errors. Torch recorded the two known Workshop
metadata HTTP 400s. The dev configuration and mod links matched
after shutdown. The forced stop leaves graceful unload untested.

All 15 deliberate regressions failed targeted checks. After restoration
408 focused checks passed, including a scratch repeat test. Astra
found that a click during the cooldown could cancel a report. The
fix passed 44 independent host and guest simulations covering 0–21
elapsed updates. A one-tick error failed at 17 on both paths. Astra
approved the recheck. These simulations do not verify a real paste.

## Phase 11 Task 16 — Measure clipboard precision

The [precision amendment](plans/2026-12-21-phase-11-task-16-pin-precision.md)
landed in `ef393a3` and the implementation and tests in `a7580c2`.
After a successful exact export, `MeasureClient` asks `PinXml.Clipboard`
for the [shorter text](Content-XML.md#precision-of-copied-pins).
It rounds the original doubles with midpoint ties to even, prints
invariant decimals and wraps a rounded yaw of 360° to zero. The
exact placement and its XML stay together. The server, protocol,
preview and separate Ground tool keep their previous precision.

The client reads the proposed pin with `DefinitionBuilder.Pinned`.
Each stored offset must be within 1 mm. Ground keeps the `1e-5`
unit heading direction check. Fixed uses `PlanJob.Local` and checks
the combined rotation across all three axes. Both rotation and the
shortest change in `PinnedTurn` must stay within 0.005°. Switching
between Forward and Up near vertical also forces a complete fallback.
The live check covers the local frame. The exact API still checks
ancestor-relative heading when supplied with a standing ancestor.

### Precision replay and verification

Evidence is under `..\SY-Phase11-Work\Task16`. In the first replay
(`Local`), Hendrik confirmed tool switching and remapped Reload.
The moved truck and its settled replay differed by 0.306 mm in 3D
and 0.000039° in heading. These differences include settling.

On the revised core, Hendrik pasted Fixed truck and wheelbarrow pins
and a Ground pin with yaw 359.9979° in `SY11 Pin Precision Local`
on client `01_211_019`. Only the disposable hangar’s direct truck
slot changed. Hangar B looked correct and its Fixed paste matched
the moved truck’s XML byte for byte. This establishes agreement at
the exported precision. The separate seed 110 flat-terrain planner
check found a 0.000216 mm position error and identical axes before
physics. The actual site’s pre-physics pose was not recorded.
See `PrecisionFinal\Local` for the pins, logs and single-slot diff.

Fable’s review led to test-only refinements. The in-game delivery
check reloads the captured clipboard as a slot and checks the pose
independently of the formatter. All 269 core files matched the player
build. See `PrecisionRefinements\verified.log` and
`PrecisionRefinements\Suite-20261221-154702`. Both schemas and
5,038 unit tests passed. Run `2026-12-21T14:47:45.1114646Z` ended
with `NEXT passed=40 failed=0` and reload `2026-12-21T14:51:11.9288005Z`
with `DONE passed=46 failed=0` and `RESULT: passed`. Keen logged
no errors. Torch recorded the two known Workshop metadata HTTP 400s.
Tests caught all 11 deliberate regressions. All 215 focused checks
passed after restoration. Astra approved the final results.

### Suggested definitions from the tool

The [plan](plans/2026-12-22-phase-11-apply-suggested-frame.md) landed in
`5e8db0e` to `99a493d`. In Measure, Shift + LMB repeats the pick of the
current mode with `MeasureRole.Definition`: the suggested definition, or
the one the role on show already uses.

- **The server checks the grid.** Only it knows what a ray hits, and a
  wrong parent pick would already have replaced the selection when the
  client noticed. The request carries the main grid's entity id
  (`MeasureRequest.Expect`), and `SelectionService.Pick` refuses a group
  without it before the build is resolved. A tracked build would
  otherwise answer with an error of its own. This made `SYME` version 7.
- **The child's result stays for another try.** An applied child pick does
  not clear `MeasureClient.Last` and starts its 1,200 ticks again. That is
  longer than a reply (600) and its error (300) take, so a retry never
  turns into a live pick while the error is still shown. Do not set the
  result aside and restore it. The view would drop its binding and miss a
  split of the grid.
- **It repeats a definition in use.** Otherwise the second Shift + LMB
  would copy the uncorrected live pin.
- A press is dropped when its role was withdrawn before the update.

`SuggestedFrameTests` covers the control and the panel. No test reaches
the branch of `MeasureClient.Complete` for a pin that cannot be exported,
which is older than this change. A definition that cannot measure the
build at all is still suggested, and applying it fails.

### Tracked pieces with several poses

A record has the structure's key and not its pose, so `LivePiece.Tracked` reads every
piece in the frame of the piece as built. `HasPoses` says that this may be wrong:
the piece is tracked and its structure `HasTurnedPose`. It is a flag of its own on
both wires, as `FrameNotice` can already say that other groups respawn, which made
`SYME` version 8 and the Ground messages version 2. A role that has it and isn't
tracked is refused as malformed. A part is read from its live grids and has no flag.
The `Frame` row of Ground has no room for the warning beside `other groups respawn`,
so it has a row of its own.

### The facing of a copied piece

The [fix](plans/2026-12-22-phase-11-stripped-build-facing.md) landed in
`cd8a9e5`. Hendrik found that applying the hangar's definition to a pasted
hangar left "Axes 90 deg off". The spawned hangar has lost its Remote
Control, so the copy took the axes of its grid and its pin was wrong.

`PieceMeasurer.Rotation` now takes the facing from the stored measure of
the definition if processing removes the block that sets it
(`FacingRemoved`), the build's own pick is not such a block, and
`GridMeasure.Matches` finds the same count, size and bounds. In all other
cases the build decides as before.

- **The gravity point keeps the first facing.** `LivePiece.SupportPoint`
  measures again with the helpers counted. That second measure could
  match when the first did not, or the other way round. The point was up
  to 8.5 m off in the tests without the passed rotation.
- **What a match cannot tell.** If an armour block was replaced by a
  cockpit that faces another way, the pin fits the saved prefab and there
  is no warning. Two linked grids of equal count, size and bounds can be
  taken for each other. None of the 369 prefabs in `mods` and
  the reference mods has such a pair.
- With the fix disabled, stripped copies of Hangar #01 and Water Tower #01
  were 90 degrees off and the Feed Trough 180 (`facing-old.log`). Fence
  #01 has a `Yaw` and was right. `OriginalFrames` now requires the saved
  pose from all four, `CopiedFacingTests` covers the conditions.
- Hendrik confirmed the turned pins for a pasted Hangar #01, as parent and
  as child, in the stock offline client on 22 December 2026.

### Pick timings on a station of terminal blocks

Hendrik ran the timing copy of `cd8a9e5` on the stock offline client on
22 December 2026. Three manual picks gave the rays. A driver then replayed
them through the tool's normal input, with a simulated clipboard. The
station has 1,440 blocks in 12 x 10 x 12 cells, 1,152 of them terminal: 936 containers with 24
stacks each, 96 programmable blocks with 3 million characters of program,
48 batteries, 48 lights and 24 LCD panels. The twin has the same shape in
armour. After three warm-up rounds each row covers 30 picks, alternating
between the two. No pick was refused and none timed out. Simulation speed
stayed at 1.0. At most one request waited.

Entries are median, 95th percentile and worst in milliseconds. "Slowest
update" is the server work of the slowest update of a pick. "Builders" is
the time in `GetObjectBuilder` for terminal blocks, over all snapshots of
the action and part of the server work. "Draw interval" is the longest one
between two Draw calls during the pick.

| Action | Station | Snapshots | Updates | Server work | Slowest update | Builders | Draw interval |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Measure Parent | terminal | 1 | 0 | 5.87/7.21/8.34 | 5.87/7.21/8.34 | 3.70/4.86/6.28 | 22.67/24.16/25.05 |
| Measure Parent | armour | 1 | 0 | 1.39/2.82/3.03 | 1.39/2.82/3.03 | 0 | 18.14/19.55/19.77 |
| Measure Child | terminal | 2 | 0 | 5.66/6.54/6.61 | 5.66/6.54/6.61 | 3.65/4.44/4.44 | 22.50/23.25/23.36 |
| Measure Child | armour | 2 | 0 | 1.40/2.73/2.95 | 1.40/2.73/2.95 | 0 | 18.25/19.70/19.82 |
| Ground Inspect | terminal | 3 | 2 | 16.22/18.93/32.97 | 6.22/8.62/14.33 | 10.25/12.76/21.33 | 22.81/24.72/24.98 |
| Ground Inspect | armour | 3 | 2 | 3.97/5.49/5.51 | 1.40/2.83/2.85 | 0 | 18.14/18.53/21.64 |
| Ground Copy | terminal | 2 | 2 | 10.54/12.14/12.30 | 6.11/6.33/6.53 | 6.62/8.08/8.29 | 22.68/23.05/23.12 |
| Ground Copy | armour | 2 | 2 | 2.61/4.22/4.28 | 1.33/2.90/3.01 | 0 | 17.94/19.39/19.52 |
| Ground Adjust | terminal | 0 | 0 | 0.01/0.01/0.01 | 0.01/0.01/0.01 | 0 | 16.70/16.86/16.93 |
| Ground Adjust | armour | 0 | 0 | 0.01/0.01/0.01 | 0.01/0.01/0.01 | 0 | 16.73/16.95/17.26 |

Idle draw intervals were 16.68, 16.81 and 18.35 ms with the Measure view
and 16.66, 16.84 and 16.92 ms with the Ground view, each over 300 frames.
Hiding the views changed neither median by more than 0.01 ms. The views
themselves took 0.04 ms (Measure) and 0.21 ms (Ground) per Draw call.

- **Every pick on the terminal station lengthened a frame**, by 4.3 to
  8.4 ms, about 6 ms in the median. On armour the median was about 1.5 ms.
  The medians match the server work of the slowest update. Single Ground
  picks differ by up to 7 ms. In Inspect round 25 on the terminal station
  the slowest update took 14.33 ms and the draw interval 23.79 ms. Inspect
  round 9 on armour reached 21.64 ms with 1.39 ms of work, unexplained.
- **Most of the extra cost is the terminal builders.** They also copy the
  inventories, whose share was not measured. The whole snapshots took
  4.67, 4.60, 13.07 and 8.46 ms in the median for Parent, Child, Inspect
  and Copy on the terminal station, and 0.40, 0.42, 1.10 and 0.68 on
  armour. `GridSnapshot.ReadBlock` read them for the custom name and a
  Remote Control's main flag. [Since `38263c9`](#which-terminal-blocks-a-pick-copies)
  it reads only a few.
- **A builder read runs a script's `Save()`.** Read in the decompiled game:
  `MyProgrammableBlock.GetObjectBuilderCubeBlock` calls `UpdateStorage`,
  which runs `Save()` of a loaded script that has one and replaces the
  block's detailed info. Every snapshot of a pick does that for every such
  block. In-game scripts were off in this world and in the other test
  worlds, so neither the effect nor its cost has been observed.
- **To the usable display** Inspect took 40.47/42.13/49.32 ms on the
  terminal station and 36.13/37.70/37.72 on armour, both 2 updates after
  the click. The [host trials](#host-timing-to-usable-ground-display)
  needed 4 updates and 893 terrain calls, this site needs 51. All 60
  adjustments used the local fit (C) in the same update, B did not occur.
- **Scope.** This is the first of two series, the
  [second](#which-terminal-blocks-a-pick-copies) ran on `38263c9`. These are intervals between Draw
  calls, not GPU frames, and no network latency. Client time and the spread
  of the drawing cost are in `Stats.txt`. The counted copy adds its own stopwatch calls. The Child
  rows use a parent of nine blocks. A large parent is read again on every
  Child pick, so it adds its own snapshot.
- **The normal core** hit the same three grids with the same references in
  a second copy of the world. Hendrik's Ground panels showed the slopes the
  dev server had computed, 0.44° and 0.39°.
- **Cells in a dense wall.** The replayed ray on armour gave cell (0, 2, 0).
  The one on the terminal station gave no cell, Hendrik's pick with the
  normal core did. That was a fault of the
  [lookup at the time](#which-block-a-hit-belongs-to).

Evidence is in `..\SY-Phase11-Work\Task16\Timing`: `Instrumentation.diff`,
`src`, `fixture`, `Run.txt`, `Score.py` and the logs, screenshots and
`Stats.txt` in `Player`.

### Which terminal blocks a pick copies

Until `cd8a9e5` a Measure or Ground pick asked the game for the builder of
every terminal block. Since `38263c9`, `GridSnapshot.ReadSaved` asks only
for:

- **Remote Controls**, for the main flag. No interface for mods has it. The
  terminal property `MainRemoteControl` does, but another mod can remove
  the control or replace its getter. The builder runs no script and holds
  no inventory.
- **Blocks that a named removal rule matches** by shown name, type and
  subtype. `BlockRemoval.Named` collects the `RemoveBlocks` rules with a
  `Name` from all loaded content, as the definition that applies is known
  only after the read.

`IMyTerminalBlock.CustomName` returns the saved name if there is one, else
a generated one: the definition's display name, with the block's number in
the grid from 2 on. Only the builder tells them apart, where an unset name
is null. A rule must not match a generated name, because spawning reads the
prefab and sees none. Setting `CustomName` to the name a block already
shows does nothing, so it stays unset.

`BlockData.Name` of any other live block is null. Nothing else reads it:
`PieceMeasurer` puts it into `SourceBlock`, which only the warnings about
prefabs show. Prefab analysis, spawning and Loot read no builders of live
blocks. A programmable block that a named rule matches still runs its
`Save()`.

On the dev server a pick of 144 terminal blocks took 0.13 ms in the median
without a builder and 0.20 ms with all of them. `SelectionWorld.Builders`
counts the reads for the in-game case `live-selection`.

Hendrik repeated the [timing run](#pick-timings-on-a-station-of-terminal-blocks)
on the client with the timing copy of `38263c9` on 22 December 2026, in the
same world and with the same steps. Again each row covers 30 picks, none
was refused or timed out, and the simulation speed stayed at 1.0. No pick
read a builder, where a snapshot of the terminal station had read 1,152.
Entries are median, 95th percentile and worst in milliseconds.

| Action | Station | Server work before | Server work now | Draw interval before | Draw interval now |
| --- | --- | --- | --- | --- | --- |
| Measure Parent | terminal | 5.87/7.21/8.34 | 2.21/3.67/3.73 | 22.67/24.16/25.05 | 18.93/20.63/20.73 |
| Measure Parent | armour | 1.39/2.82/3.03 | 1.46/1.62/2.76 | 18.14/19.55/19.77 | 18.23/18.47/19.71 |
| Measure Child | terminal | 5.66/6.54/6.61 | 2.20/3.92/4.08 | 22.50/23.25/23.36 | 19.02/20.89/20.99 |
| Measure Child | armour | 1.40/2.73/2.95 | 1.44/3.00/5.32 | 18.25/19.70/19.82 | 18.28/20.29/22.39 |
| Ground Inspect | terminal | 16.22/18.93/32.97 | 6.38/8.04/8.04 | 22.81/24.72/24.98 | 18.92/20.63/20.73 |
| Ground Inspect | armour | 3.97/5.49/5.51 | 4.09/5.74/6.15 | 18.14/18.53/21.64 | 18.14/20.12/20.60 |
| Ground Copy | terminal | 10.54/12.14/12.30 | 4.20/5.91/5.92 | 22.68/23.05/23.12 | 18.75/19.01/19.36 |
| Ground Copy | armour | 2.61/4.22/4.28 | 2.66/4.18/4.26 | 17.94/19.39/19.52 | 17.95/19.81/20.07 |

- **A pick on the terminal station now lengthens a frame** by 1.0 to
  4.3 ms, 2.3 in the median, against 4.3 to 8.4 and 6.1 before. On armour
  the median is 1.5 ms in both series.
- **The remaining 0.8 ms between the stations** is mostly the snapshot,
  1.18 ms for a Parent pick on the terminal station and 0.45 on armour.
  Which part of reading a terminal block takes it was not measured.
- **The longest interval was on armour**, 22.39 ms in Child round 18. Its
  server work took 5.32 ms, its snapshots only 0.53. The cause is unknown.
- **Scope.** The director was on in this run and off in the first. The log
  shows no spawn. Network time and in-game scripts are still untested.

Evidence is in `..\SY-Phase11-Work\Task16\TerminalReads`: `Run.txt` and the
log, screenshots and `Stats.txt` in `Player`.

### Which block a hit belongs to

Until `38263c9` Loot often refused clear hits with "Ambiguous or missing
block", for example on the ports of cargo containers. `BlockAt` rejected a
hit within 2 cm of a neighbour's world-aligned box, which grows on a tilted
grid, and one where the game's exact intersection gave another block or
distance. Since `63e4d7d` it works like this:

- **The rule** is that of the game's welder for blocks with collision. Take
  the cell 5 mm behind the surface. If it is empty, `FixTargetCube` gives
  the nearest occupied one around it. The first is read in
  `MyDrillSensorRayCast`, the second in `MyCasterComponent`. There is no test
  for close neighbours any more, so the nearest block counts.
- **Moving parts** are our addition. A door leaf has a physics body of its
  own, so go up its parents to the block. By its model bounds the leaf of an
  open large door reaches 23 cm into the next cell. The suite hits it 12.5 cm
  in.

Measured on the dev server with random rays at tilted grids, against the
cells of the physics shape that was hit:

| Scene | Hits | Right before | Right now |
| --- | ---: | ---: | ---: |
| Four walls, 192 blocks each | 31,718 | 14,297 | 31,718 |
| Nine example prefabs | 61,672 | 24,182 | 61,484 |

Before, nearly all others were refused. Now none is. The game merges box
shapes of neighbours, and there "right" only means a block within the merged
shape. All 1,335 hits on inventory blocks with a shape of their own gave that
block. The limits:

- **Wrong blocks** on 188 hits of the prefabs, 16 before, mostly on armour slopes, panels and railings.
  On the Wheelbarrow it was 342 of 5,758, as its neon tubes lie on the surface
  of other blocks.
- **Tyres.** Where a tyre reaches into a cell beside its block, the block
  there can be named. That concerns only wheels that share a grid with other
  blocks. A refusal near them cost 201 right picks to avoid one wrong one.
- **Blocks without collision,** such as cameras, sensors, control panels and
  many interior lights, let the ray through. The block behind is named. The
  welder does find these.

`LiveSelectionTest.CheckFaces`, `CheckLeaf` and `CheckNeighbour` hold this.
The probe is in `..\SY-Phase11-Work\Task16\BlockPicking`, its results in
`evidence`: `probe3.txt` before, `rule-final.txt` now and `rule1.txt` with
the refusal near wheels.

### Grids out of range of the player

A dedicated client only has the grids within the sync distance, 3 km in the
test world. The first dedicated run on 22 December 2026 showed two faults on
core `63e4d7d`. Ground called a grid out of range "Moved or stale", and
Measure wrote "preview unavailable" near the middle of the screen. The
[plan](plans/2026-12-22-phase-11-range-notices.md) lists every other place
that shows a status text. None of them had to change.

- **Ground.** `GroundClient.OutOfRange` asks the reader for each member of
  the trial when the panel is drawn, so nothing has to be kept in step. It
  applies to guests only. A host has every grid, so there a missing one is
  gone. Disabled physics or a removed wheel still read "Moved or stale".
- **Measure.** `MeasureView.Outlines` prepares the outlines as `Draw` does,
  and the panel shows the result right before they are drawn. The server
  watches only the parent, so a deleted child looks the same as one out of
  range. The line says "out of range or gone" for that reason.
- **Text column.** `PreviewLayout` still has its own text for the case that
  the panel does not fit the window. With a panel it writes only the tags,
  and these may now use the room beside and below the panel.
- **Panel rows.** The Measure panel holds 13 rows instead of 8. A crowded one
  now also shows references and the offset it had to leave out before.

The changes are in `d2f6b51` and `8611a7f`. 5,204 unit tests and all 47 cases
of the full suite passed on `979c636`. The suite draws nothing, so only unit
tests and players can check the texts.

## Phase 11 closing

Hendrik closed Phase 11 on 22 December 2026. The mods, tools and plugins are
those of `979c636`. The unit tests are those of `d0de1b9`.

- **Versions.** Game `01_211_019`, Torch `v1.3.1.407-master`. Core `979c636`
  is on the Unlisted test item, 269 files. The example is unchanged.
- **Automated.** 5,210 unit tests passed on `d0de1b9`. `RN-suite` on `979c636`
  ended with `NEXT passed=41 failed=0` (run `2026-12-22T10:29:52.2182166Z`)
  and `DONE passed=47 failed=0` (run `2026-12-22T10:33:31.2938367Z`). The
  forced stop leaves a graceful unload untested.
- **Players.** One account passed the offline checks and eight dedicated runs,
  among them a real non-admin join (run 8) and live demotion and promotion
  (run 6). Runs 1 to 5, 7 and 8 used `63e4d7d`. Only the notices for grids out
  of range changed after it.
- **Against Phase 10.** Same defaults, recorded plans and spawned clusters as
  `8bedc7c`. Only the harvester's recorded measures moved, by up to 0.002 m.
  These changes are intended and can be noticed:
  - Routine service lines go to the world log, and only with `Logging.Debug`.
  - `<Settings>` in a manifest and a single brace in a datapad title are errors.
  - Unexpected failures say "Check the server log." in chat.
  - A fixed pin may have a `Yaw`.
  - Spawned blocks have no builder.
- **Reviews.** A fresh Opus reviewer and, at Hendrik's request, Fable read the
  whole phase. Neither found a fault in the mods that must or should be fixed.
  Two gaps in the tests are closed. Three rules are held only by the in-game
  suite, among them the admin check of the commands, and no real Phase 10 save
  was loaded. Both are with the missing tests of
  [phase 11a](plans/2026-12-09-roadmap.md#open-points-that-belong-to-a-phase).
- **Left as it is.** By source reading, not reproduced: after a failed engine
  start a Measure click can say "No reply. Check your connection." and a report
  "Retry once connected". The cause is in the server log.
- **Skipped.** Hendrik dropped the in-game check of a copy against an arriving
  report. Unit tests cover the order.
- **Open.** The [two-player checks](plans/2026-12-21-phase-11-task-16-acceptance.md#two-player-checks),
  the other [player checks](Handoff.md#open-player-checks)
  and the [welder subtype](Handoff.md#before-public-release)
  before a public release. The [backlog](plans/2026-12-09-roadmap.md#post-release-backlog)
  holds the processing preview (Task 15) and parked rovers in Ground.

Each result with its evidence folder is in the
[Phase 11 handoff](plans/2026-12-15-phase-11-handoff.md#task-16-results).

## Authoring tool decisions

- Use one reusable native `HudPanel` for a compact tool strip and a
  separate details panel at the upper right of the camera viewport.
  Keep Text HUD API out of the dependencies. The parent persists while valid.
  The sand-colored line tracks the existing 1,200-tick Measured lifetime.
- Reload cycles Measure → Loot → Ground. In Measure, left-click
  acts and right-click switches Parent and Measure. With a parent set,
  Shift + right-click cycles Auto, Fixed and Ground. A new parent resets
  placement to Auto. Shift + left-click repeats the pick with the
  definition on show, on the same build only. Without one it is a plain
  click. This [replaces](plans/2026-12-22-phase-11-apply-suggested-frame.md#design)
  the Task 12 rule that Shift never changes a left-click. Ground has [its own controls](plans/2026-12-21-phase-11-handoff-archive.md#step-4c--controls-and-hud).
- Both Measure interfaces require an explicit parent. Never infer the parent
  from support. A client checks equip state before handheld picks
  and clipboard writes. The server independently checks session,
  ownership and access. A parent request can finish silently after unequip.
- Share measurement, previews and clipboard permission with chat.
  Handheld results stay on the panels, including frame and Ground warnings.
  Show handheld failures in the upper-right footer for 300 ticks. Typed commands
  still reply privately. Say `Sent to clipboard`. Only a paste proves delivery.
- In Loot, right-click cycles Inspect → Preview → Overlaps and left-click acts
  on the aim. Inspect copies one `<Block ... />` selector. An empty subtype copies
  the type alone and keeps **Matches every subtype of this type** visible until
  the next Loot action, mode change or exit.
- The wheel selects **Loot rules** for an untracked build. The first notch
  reselects the last paste scan's key, even after that scan is gone. `/sy loot clear`
  or a lost connection forgets it. An explicit choice wins on the same paste. A click
  alone reuses a key only on the same live group. Tracked pieces always use their
  effective rules. Typed previews of pastes need a named set. Only a click after the
  final choice is drawn can scan it.
- Preview shows eligibility and never rolls loot or changes inventories. Overlaps
  filters the same scan. A visible result stays live and is cleared after 3,600
  updates hidden. Edits and lost access invalidate it. See the
  [Task 14 decisions](plans/2026-12-21-phase-11-handoff-archive.md#task-14-decisions-and-commits).

## Code and game constraints

- **Selection.** Hosts call directly online and offline. Guests send a
  camera ray. A definite grid hit suffices for measurement. Block tools
  require the cell. Chat requires an explicit parent. [Tracked pieces](#phase-11-task-8a-static-measurement-references)
  prefer a static measurement reference. Embedded groups in either role
  give `MeasuredOnly` and owner advice. Only `Exportable` can yield XML.
- **Live frames.** A name can suggest `as`. Only an explicit key or
  Shift + left-click applies the definition. Read orientation before virtual removal, measure bounds
  after it and survey the original blocks. A copy that lost its facing block
  takes the [saved facing](#the-facing-of-a-copied-piece). See the [author guide](Content-XML.md#measure-an-original-build).
  Preserve the selected parent and clipboard on inconclusive support. Static children
  require Ground. Fixed preserves pose. Ground keeps horizontal offset
  and yaw and recomputes pitch and roll.
- **Task 13.** Separate [observed support](#phase-11-task-9a-irregular-support),
  planned placement and physical clearance after settling. Any physical
  floor can supply a hit. Only a continuous intact full-cube layer can
  serve as a barrier. Keep the 100 mm clearance margin in view because
  tread can extend 28.4 mm past the cylinder. [Wheel pivots](#task-10b-wheel-roll-and-placement)
  ignore spin while the full box retains wheel corners. Different saved
  and live rolls can shift ground pins on slopes. Physical slope replay
  remains open. Fixed trials showed up to 507 mm of rebound.
- **Shared systems.** See [session and placement](notes/grids.md#spawning-a-piece),
  [tracking](notes/tracking.md#who-owns-a-grid),
  [persistence](notes/tracking.md#world-saves),
  [settings storage](notes/tracking.md#files-in-world-storage),
  [commands](#admin-commands-design-9)
  and [signals](plans/2026-12-14-phase-11-task-5-live-signals.md).
  Update generated help and parser tests together. XML changes require
  examples, origins and both regenerated schemas.

### Loot and processing

Keep [prefab processing](plans/2026-12-13-phase-9-loot-and-datapads.md)
separate from [live loot](notes/loot.md#the-roll).
Preserve player deposits and account for inventory event re-entry.

## Testing and tooling (design §13a)

- The game's editor link: `VRage.Game.SessionComponents.MySessionComponentExtDebug` listens on
  loopback TCP 13000, client only (`IsRemoteDebuggingSupported`). Fixed message structs for the
  Animation Controller (`AC…Msg`), Behaviour Tree (`SelectedTreeMsg`) and Visual Scripting
  (`VS…Msg`: entities, waypoints, triggers, save world) editors. No message loads a world, runs
  a command or quits. Not in the mod whitelist (`MySpaceGameDefaultIlChecker`), and network
  types aren't allowed for mods. A plugin could add a handler, but gains nothing over its own
  local pipe.
- **Looking at plans without the game:** `projects\PlanPicture` plans a theme of the example
  content on a made-up terrain and draws the clusters from above, one cell per seed
  (`dotnet run --project projects\PlanPicture -- Farm --seeds 1-6 --slope 5`; `--ridges`,
  `--addon`, `--out`, `--cell`). The anchor is dark, pieces with a static grid blue, those
  without orange; an arrow shows the heading, a thin line the parent, the circles the
  plan's radius and its bound. It borrows the unit tests' content loader and terrains.
- **Recorded plans.** `projects\ScrapyardUnitTests\Planning\Recorded` holds plans as text.
  When one differs, the test names the first line that does and writes what was planned
  beside the test assembly (`FarmPlans.Actual.txt`); it is copied over the recorded text
  only when a rule or the order of draws was meant to change. The in-game case does the
  same with `mods\ScrapyardTests\Expected\ClusterPlans.txt`.
- VRageEditor comes with the Mod SDK, `SpaceEngineersModSDK` in the Steam library.
- The unattended suite uses `SY-Torch-DevServer`.
  The separate `SY-Torch-Player` instance is reserved for hands-on tests.
  See [Testing.md](Testing.md) before running either.
- Confirmed in the game (2026-12-09): the script loader follows a directory junction inside a
  mod's `Data\Scripts` folder. The testing mod links the core's source this way, and the game
  compiled both into one assembly, `ScrapyardTests_ScrapyardTests` (`<mod>_<script folder>`).
  The core alone compiles as `ScrapyardCore_Scrapyard`.
- `WriteFileInLocalStorage` put the result file in
  `%AppData%\SpaceEngineers\Storage\ScrapyardTests_ScrapyardTests\`, the folder named after the
  assembly. A session component that is updated before simulation got its first update about
  ten seconds after `LoadData`, when the world had finished loading.
- A mod can write test results with `WriteFileInLocalStorage` (lands under
  `%AppData%\SpaceEngineers\Storage`).
- Script assemblies: `MyScriptManager.LoadScripts` compiles each first-level folder under
  `Data\Scripts` as its own assembly, and warns about `.cs` files placed directly in `Scripts`.
  All scripts of one mod must sit under a single such folder to share internals. The compiler
  is fixed to `LanguageVersion.CSharp6` (`MyScriptCompiler`).
- Project setup follows the user's other mods (`BlockPicker`):
  MDK2 packages `Mal.Mdk2.References` and `Mal.Mdk2.ModAnalyzers`, here without the packager.
- The MDK2 whitelist analyzer covers source files linked into the project from another folder,
  and also generated files: it rejects `InternalsVisibleTo` and the SDK's generated assembly
  attributes (`MDK01`). Keep `GenerateAssemblyInfo` off in projects that use it.
- The whitelist analyzer rejects every type from a referenced project (`MDK01` on our own
  `IntRange`), so a mod project can't reference another mod's project. Compile the shared
  source files into each project instead. `Type.Assembly` is not whitelisted either.
- **Reading an in-game test run.** The testing mod can't report its own failure to compile or
  load: no code runs then, and a result file from an earlier run stays on disk. Whoever reads
  the result must (1) delete `ScrapyardTestResults.txt` before starting the game and treat a
  missing file as a failure, and (2) check the game log for compile errors of the mod. The
  run script of phase 2 does both; until then it is a manual rule. The file is rewritten after
  every test, so a run that dies shows how far it got and has no `DONE` line.

### Test runs on the Torch dev server (phase 2)

- **A dedicated server refuses local mods.** `MyWorkshop.DownloadWorldModsBlockingInternal`
  returns an empty result for any mod with `PublishedFileId == 0` when `Game.IsDedicated`
  ("Local mods are not allowed in multiplayer"); Torch's `ModsDownloadingPatch` then throws on
  the empty result. A second place fails later: the setter of `MyDedicatedServerBase.Mods`
  calls `ModItem.GetModData()` on every mod to add up Workshop sizes, and a local mod has none
  ("Mod data not initialized").
- **The plugin `plugins/ScrapyardTestHost` patches both** (Torch `PatchShim`). For the download
  step it removes the local mods from the list and inserts them again afterwards, at their old
  places. It must be the same list object: `ModItem` is a struct, and the step attaches each
  Workshop mod's download data to the entries of the list it is given. Handing it a filtered
  copy left a Workshop mod in the same world without its data, and it then failed to load.
  Giving a local mod dummy data doesn't work either: `ModItem.GetPath()` uses the data's folder
  when data is set, and `<ModsPath>\<Name>` only when it isn't.
- With the patch, the server loads a local mod from `<instance>\Mods\<Name>` (a junction
  works) and compiles its scripts as the client does. A Workshop mod in the same world still
  downloads and loads (checked with mod 3830005764).
- **Start:** `Torch.Server.exe -autostart -nogui -noupdate -testplugin <folder>`. The folder is
  the plugin's build output, `plugins\ScrapyardTestHost\bin\x64\Debug\net48`. From start to a
  finished test run took about 12 seconds with the first cases (2 to 3 minutes with those of
  phase 6, see *Running the tests*). The run starts it with
  a hidden console window, so that it doesn't take the input focus (`-ShowServer` shows it).
- **Result file on the server:**
  `<instance>\Storage\ScrapyardTests_ScrapyardTests\ScrapyardTestResults.txt`.
- **Stopping:** Torch doesn't exit when the session stops. The run ends the process it
  started (`Stop-Process`); it exited within seconds each time. Since phase 11a the
  second session is stopped first, see [below](#stop-at-the-end-phase-11a). When loading
  the world fails, the process exits by itself after a while with code -1073741510.
- **The server loads the world it ran last, not `LoadWorld`,** unless
  `<IgnoreLastSession>true</IgnoreLastSession>` is set in `SpaceEngineers-Dedicated.cfg` (the
  last world is recorded in `Instance\Saves\LastSession.sbl`). `Run-Tests.ps1` sets it, and
  fails the run when a "Loading session:" line of the game log names another world, or when
  there are fewer such lines than starts of the server. Until phase 3
  task 1 the script missed this, and the runs used a stale world copy with the same content.
- The server's logs are `Logs\Keen-<date>.log` (game) and `Logs\Torch-<date>.log`, both appended
  across runs on the same day; read only the part written by the current run.

### Running the tests

- From the repository root, `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590`
  builds the solution, runs the unit tests and starts both Torch sessions
  in sequence. The final Phase 10 server run took 209 seconds including
  both starts. The script defaults to 590 seconds. Check `-ServerPath`
  or `SCRAPYARD_TORCH` before running. The fallback is
  `SY-Torch-DevServer` next to the repository. The script replaces
  `SYTest`. Never point it at the player server. `-SkipUnitTests` and
  `-SkipServer` are available for partial runs.
- Exit code 0: all passed. 1: a unit test or in-game test failed. 2: the run itself failed.
  The last output line is `RESULT: passed`, `RESULT: failed` or `RESULT: run failed: <why>`.
- **An error the engine logged fails the run** (since phase 7 task 5). What the game calls
  into the engine (the tracker's event handlers, a spawn's completion) catches everything
  and logs `Scrapyard: error: ...` instead of throwing: the tracker into the game log, a
  spawn's completion through the piece factory's log, which is its runner's (since the
  phase 7 review; before, it threw into the game). No case can read the game log.
  So the script looks through the run's part of the log, both sessions, for that text: each
  such line is printed (cut after 300 characters) and the run ends with `RESULT: failed`,
  exit code 1, even when every case passed. No case logs such a line on purpose: a case that
  provokes errors gives its `SpawnRunner` a log of its own (the constructor's fourth
  argument, `Action<string> log`, since phase 7 task 6), which gets every line the runner
  writes, whole and with the `Scrapyard: ` prefix, and asserts on that. `clusters-tracked`
  checks each part's errors at the part's end, and at the case's end fails on an error
  line of its log that no part looked at (logged between parts, or after the last). The session's runner
  writes into the game log, as the runners of the other constructors do.
- **The in-game tests run over two sessions of the server** (since phase 7 task 2), so that
  cases can check what a save keeps. `GameTestList.First()` is the first session's list; its
  last case saves the world with `MyAPIGateway.Session.Save()`, and no other case saves.
  Since phase 7 task 7 that case is `half-cluster-saved-first`, which saves in the update
  its cluster is half placed (and saves when it fails too, so that the second session
  runs); what is to be in the save is prepared by the cases before it
  (`table-saved-first`, `session-handover-save`). The
  session's result then ends with `NEXT passed=<n> failed=<n>` in place of `DONE`. The script
  ends the server, checks that the world's `Sandbox.sbc` was written during the run, and
  starts the server again on the same world folder, without a fresh copy. The testing mod
  finds the result file ending with `NEXT`, runs `GameTestList.Second()` and writes one result
  with both sessions' lines and a `DONE` line with the counts of both. A first session with
  failed cases is still followed by the second. The timeout is for both together.
  Run: the second session took 15 s after 123 s for the first. Since phase 7 task 7:
  123 s and 21 s, both counted from the start of the server. Run on 2026-12-11 (phase 7
  task 9, two runs): the first session ended after 135 s and 140 s, the whole server part
  after 159 s and 165 s, as `Run-Tests.ps1` reports them from the first start. After the
  phase 7 review (20 cases in the first session, 4 in the second): 143 s and 171 s, and
  134 s and 162 s after its second round.
- **What the script takes as a failed run** (since the phase 7 review): `Sandbox.sbc` and
  `SANDBOX_0_0_0_.sbs` missing after the first session, or no newer than the start of the
  run, give `RESULT: run failed: …` (exit code 2), the missing one named. A result that
  counts no case (`DONE passed=0 failed=0`), a first session that ran none, or a second
  session that ran none (the `DONE` counts no more than the `NEXT` did) is a run failed
  too, not a pass.
- **The cases that must report are listed by hand** (since the phase 8 review, which
  showed that a case taken out of `GameTestList`, one listed twice or an emptied second
  list still gave `RESULT: passed`). `tools\InGameCases.txt` names the cases of each
  session under `[first]` and `[second]`; a case added to or taken out of `GameTestList`
  is added to or taken out of that file too. The checks are functions in
  `tools\RunChecks.ps1`, which `Run-Tests.ps1` loads, so they can be fed made-up reports
  and logs without a server. Each session's report must have its `RUN` line first, its
  `NEXT` (first session) or `DONE` (second) line last with the counts of its own lines,
  and nothing but `PASS` and `FAIL` lines between (a line ends with LF or CRLF; a blank
  line, a carriage return elsewhere, a `RUN` line without an identifier and a count too
  large to read are problems); each session's lines must name its
  cases, each once and no other; the final report must begin with the first session's
  lines, and the two `RUN` lines must differ. Whether a case failed is taken from the
  counts these checks found, not read a second time. Anything else is
  `RESULT: run failed: …`. A line of a session's director before the log's first
  `Loading session:` line belongs to no session and is a problem of its own.
- **The order of the session components in an update** (read, `MySession.ComponentComparer`):
  by `Priority`, and with the same priority by the full name of the type, ordinal. So the
  core's `Scrapyard.Game.ScrapyardSession` runs before `Scrapyard.Tests.GameTestSession`:
  a case's update sees the tracker's and the runner's update of the same tick done, and the
  game's spawn callbacks of that tick come before both. Run: `half-cluster-saved` saw the
  record in the update its anchor arrived, with the truck `Started` by the runner's step.
- The cases of the second session that look at what was saved use the session's own
  table, tracker and runner, as the session saves those. Because of `commands-spawn` and
  the cases before, that table is not empty: they assert by cluster id, never by a count.
  `half-cluster-saved-second` comes before `table-saved-second`: it checks its record as
  the load left it, and the closes of `table-saved-second` come last.
- A case of the first session leaves something for a case of the second with
  `SessionNotes.Set(name, value)`, read with `SessionNotes.Get(name)`: the file
  `ScrapyardTestNotes.txt` next to the result file. It is outside the world on purpose: what
  the world kept is what the cases check, so it can't carry the expectation. The pair
  `session-handover-save` and `session-handover-load` proves the second session is on the
  saved world: a random number noted, set as a world variable, and found again. Since
  phase 7 task 7 the first of the pair only notes and sets; the last case saves.
- Starting the dev server by hand on a result file that ends with `NEXT` (a run that stopped
  between its sessions) runs the second session's cases only. Delete the result file to get
  the first session's.
- **A third session on demand** (since phase 11a): `-DamagedTable`, see
  [below](#a-damaged-cluster-table-phase-11a).
- What it changes on the dev server, all inside `Instance`: links in `Mods`, the world
  `Saves\SYTest` (replaced by a fresh copy of `tests\worlds\SYTest` on every run, with autosave
  set to 0), the `LoadWorld` entry in `SpaceEngineers-Dedicated.cfg`, and the old result file
  and notes file, which it deletes before starting.
- It refuses to run while a `Torch.Server.exe` from that folder is running, and ends only the
  process it started.
- A mod that fails to compile shows in the game log as `MOD_ERROR: <mod name>`, followed by
  "Compilation of ... failed:" and one `MOD_ERROR` block per compiler message with file, line
  and text. A mod that fails while loading shows as `MOD_CRITICAL_ERROR: <mod name>`. The
  script watches for both while it waits and stops at once.
- The test world `tests\worlds\SYTest` is a survival world with one planet (EarthLike) and
  `ScrapyardTests` as its single local mod. Economy, encounters, cargo ships, container drops,
  wolves and spiders are off. It holds five grids near the start position (the respawn
  vehicle), which count as player grids for clearance checks; tests that need clear ground
  pick a spot away from the start. `.gitattributes` keeps git from touching its line endings.

### Checking a content mod (phase 12)

`tools/Check-Content.ps1 -Mod <folder>` checks any content mod on the dev server, without a
player. It never needs the core mod, as the testing mod has the engine's scripts in it.

    powershell -File tools/Check-Content.ps1 -Mod mods\ScrapyardExample -Output C:\Temp\check

- **Before the server starts** the manifest and its files are held to `Scrapyard.xsd`. The world
  then has only the testing mod and this one, linked as `ContentCheck-<manifest id>`.
- **The steps**, each a case of the testing mod in `Tests\Content`, picked with `-Steps`:

| Step | Writes | What it does |
| --- | --- | --- |
| `load` | `Messages.txt` | The content must load without an error. Always run |
| `measure` | `Measures.txt` | The measures, in the form of `PrefabMeasures.txt`, a turned pose after its structure |
| `places` | `Places.txt` | Asks at 200 places all around the planet whether each structure can stand there |
| `pieces` | `Pieces.txt` | Spawns every structure, watches it for 900 ticks and measures each piece |
| `themes` | `Themes.txt` | Looks for a site for every theme, 1000 times, and counts what found room |
| `clusters` | `Clusters.txt` | Spawns whole clusters of every theme, until each structure stood once |
| `rows` | `Rows.txt` | No check, and only run when asked for. See below |
| `tour` | `Tour.txt` | The same, with clusters of every theme. Not together with `rows` |

- **What is spawned.** A structure with pinned slots is spawned once for every structure each of
  those slots can give, through nested pools too. The other slots get their first structure.
  Chances, counts and conditions are not asked. A structure with poses is spawned like that in each
  of them, and what stands in a slot comes in each of its poses and at each yaw of the slot. One
  without a static grid is spawned once more, at the steepest place that takes it and is free. The
  first place tried comes from the structure's own name, so it stays the same whatever else is
  checked, unless another spawn of the same group has it already. So a piece can stand elsewhere
  with `-Only` than in a whole run and do something else there: Rail Bridge 1A lost a block at place
  193 and none at place 1. Set the bound of an accepted line from a whole run.
- **Poses and yaws in the lines.** `CheckJobs.Forms` gives the definitions a structure can stand as.
  Every step but `load` and `themes` looks at each of them. A pose that turns the structure stands
  after its id, and the yaw of a piece that has one drawn stands before the piece:

      Flatliner #01, pose 2, place 3, slope 1.0°, yaw 180, piece 1 Skuda #01, pose 3: moved 0.03 m, …

  An accepted line names the pose too, as in `Flatliner #01, pose 2: turned up to 9 | why`. One
  without a pose is about the structure as built only. In a slot with `Poses="false"` nothing is
  turned. The place and the headings of what is as built and at the first yaw are worked out from the
  same text as before there were poses, so the bounds of accepted lines keep their meaning.
  One gap: a structure whose poses are all turned is not looked at as built, though a scattered or
  line slot with `Poses="false"` stands it like that. In a pinned slot of a structure it is.
- **How the themes are looked at.** A placement job for each theme, five times at each of the 200
  places, with the director's site checks and settings and a player who stands still there. It ends
  where it would spawn. Each job's seed comes from the theme's id, so a theme does the same whatever
  else is checked. In `Themes.txt`:

      Theme Works: sites at 986 of 1000, 11 candidates on average
      Theme Works, piece slot 1 (NPC-SY) Tower Crane #04: rolled 0.499 a cluster, 496 at the sites, 178 stood OVER: no room 65 %

  - `rolled` is from 100,000 clusters that were only rolled, so it shows the odds of the XML.
  - The slots of the theme's structures are told under the theme. Those with the same number and pool
    are one. An anchor that is a line has an entry too, `anchor`, without its first piece.
  - More than 20 % of the jobs without a site, or of a slot's pieces without room, is over the limit.
    A slot with fewer than 20 pieces is not judged.
  - A theme for other planets has the line `Theme X: not on this planet`.
  - A job whose finished plan is refused has no site either. A tall piece can reach nearer to the
    player than the level circle its site was asked for with.
- **Which clusters are spawned.** Three of each theme, with the seeds 0, 1 and 2. Then, for each
  structure and pose that hasn't stood by then, the next seed that rolls it in the first theme that
  can give it, ten times at most. What still found no room is `never stood`, as is a structure that
  no theme gives. With `-Only` it is about the structures that the themes named can give.
- **Whose line it is.** `Clusters.txt` writes each piece for itself, as piece 0, but one in a pinned
  slot of a structure for that structure, with its number there. So the accepted lines of
  `Pieces.txt` hold for clusters too. A line of `Clusters.txt` names the theme and the seed:

      (NPC-SY) Hangar #01, theme Farm seed 6, place 59, slope 0.0°, piece 3 (NPC-SY) KCLang Truck #03: moved 0.50 m, …

  A line for a row of pieces has their parent's number in the whole cluster.
- **Up to 16 spawns stand at once,** each at a place of its own. A spawn that finds none because the
  others have the places that would take it waits for a later group. So `no place` and `dropped` mean
  that all 200 were asked. Only a piece in a pinned slot of a structure is over a limit when it is
  dropped. For the others the step `themes` says how often they find room.
- **The limits.** A piece may move 1 m, or 2 m with several grids, and lean 15°. One pinned to a
  loose piece is measured from its place on that and may lean any way. Its other grids and parts may
  move 2.5 m. `moved` and `turned` follow the largest grid, which must be slower than 0.1 m/s at the
  end. No block and no grid may be lost, and grids on wheels and rotors must stay linked.
- **Static grids** must stay static and may move 0.01 m and turn 0.1°. Every one is measured, as the
  largest grid can be a loose one: on Rail Bridge 1A it is a train car.
- **How a line joins.** After the pieces of a spawn comes a row for each of its lines, such as
  `Hangar 01, place 17, line Track of piece 0: 3 pieces, steps 0.12 -0.31 m, holes 0.0 20.0 m`. A
  step is the height of a piece over the one before it, a hole the open ground between the two. A
  line that starts at an `Offset` begins with the join to its parent. Both are those of the plan and
  have no limit. A line of entries written into the slot is called `entries`.
- **Accepted findings.** Whatever passes a limit, and every warning of the load, fails the check
  unless `-Accepted <file>` has a line for it with a reason. The forms are in the script's help. An
  accepted line that fits nothing is told, but fails nothing.
- **Exit code** 0, 1 and 2 and the `RESULT:` line are those of `Run-Tests.ps1`.
- **A broken `.sbc` makes Torch start itself again** as a new process, which the script had not
  started. `End-Server` ends that one too, for both scripts.

- **A world to look at.** `-Steps rows` stands every structure once in each of its poses and saves
  the world into the folder `Rows` of the output folder, with `ScrapyardCore` and the mod under its
  manifest id in the list. First come the structures that stand by themselves in any file, then
  those in pools, both in the order they are written. Each file starts a row, so one with both kinds
  has rows in two places. A row is 400 m long at most. All pieces look at who stands before the
  rows, 15 m apart and 30 m from row to row. The slots of the buildings take their pools' structures
  by turns. The layout is tried in the savannah, then at each of the 200 places, until one takes
  them all, else the one that takes most is used. `Rows.txt` has what stands where. To play it, the
  player's character has to be put into the world, as a save of the server has none.
- **A tour of the themes.** `-Steps tour` stands three clusters of every theme and saves the world
  into the folder `Tour` in the same way. Each theme has a row, 500 m from cluster to cluster and
  from row to row. A cluster looks up to 2 km around its place for the nearest spot where all that
  was rolled for it has room and that is 20 m from the others, else it takes the one that drops
  least. So the tour shows the themes at their best: how often something finds no room is what the
  step `themes` tells. The first cluster of a theme has the seed 0. The other two take, of 500
  seeds, the one that shows most slots the theme has not shown yet, then one with another anchor.
  The place is always the savannah. `Tour.txt` has what stands where, and what found no room. A
  world's settings are stored under its session name, so a copy needs a folder of that name for its
  `ScrapyardSettings.xml` to be read.
- **The savannah** is the place for worlds to look at, `CheckPlaces.Savannah`, chosen on 25 December
  2026 after the first tour had stood in a forest. It was searched in the game's height and biome
  maps of the EarthLike, with the rules of `PlanetGeneratorDefinitions.sbc` for trees. Biome 85 of
  the maps has none, and old grass within 20° of the equator has them only at the edges of woods, in
  biome 113. So trees can stand on 12 % of the tour's area instead of 52 %, and there are about 1/40
  of them. The mean slope is 4°, as at the place of the first tour.

Run on 23 December 2026 on the example mod: 14 structures, 21 spawns in 2 groups of 15 s, the whole
check 50 s. Dumpsters moved 0.03 to 0.05 m, trucks 0.03 to 0.50 m and harvesters 0.73 to 0.83 m, as
in `example-clusters-stand`. One finding: a part splits off Rail Bridge 1A and ends some 9 m
from where it came loose.

### Stop at the end (phase 11a)

- **The second session is stopped, not killed.** After `DONE` the script writes a request
  file into the instance folder. `ScrapyardTestHost` sees it in `Update()`, deletes it and
  calls `Torch.Stop()` from another thread, as `Stop()` waits for the game thread. It then
  logs `ScrapyardTestHost: stopped: clean`, or what was left. The script ends the process.
- **What is checked:** the session's statics are null, both world variables are gone, no
  `Scrapyard: error:` line came, and the save at the stop is newer than the request. Its
  `Scrapyard.Table` must have a later clock than the one the session loaded, as the game
  keeps the loaded one until the mod sets another. The save needs `AutoRestartSave`, which
  the script sets.
- **The end of the unload is taken from `MySession.OnUnloaded`.** The game leaves
  `MySession.Static` set when Torch stops it, so that says nothing.
- **The first session is still killed.** A stop would save again, over the save made in the
  middle of a spawn. The script has the plugin write out the logs first and waits for it.
  Otherwise the last lines, an error among them, could be lost.
- Run: the stop took 2 to 3 seconds and was clean in every run of the finished check.

### Far from the origin (phase 11a)

A `float` holds a position at 10,000 km only to the metre. Near the origin a slip to
`float` costs at most 2 mm per axis, which hardly any test sees.

- **In the game.** `tools/Run-Tests.ps1 -FarPlanet` moves the fresh copy of the world by
  (10,000,123.37, −10,000,217.61, 10,000,089.83) m and runs the same cases. The committed
  world is not changed. The offset is uneven because a `float` still holds whole metres
  there, so a round one would hide a slip. The run fails if an entity or a pilot was left
  behind, or if the game had the planet elsewhere.
- **`positions-precise`** compares the up direction and the ground at 24 places, the pieces
  of a cluster and its entry in the table with `Expected\Positions.txt`. Those figures are
  taken from the planet's centre, so they hold at both places. The pieces are measured while
  they stand, not as they arrive. `pieces-stand` covers the arrival.
  **`positions-reloaded`** checks in the second session that the save changed none of them.
- **Recording again.** When a case differs it writes `Positions.Actual.txt` beside the
  result file. Copy it over the recorded one only from a run at the origin, and only when
  the change was meant. Then run with `-FarPlanet`, which must pass on it.
- **In the unit tests.** `FarRun` makes a calculation near the origin and far from it. Both
  must agree within 1 mm, directions within 1e-8, and every decision exactly. It is then
  repeated with one input at a time rounded to `float`, which must change the result.
  Otherwise the test could not have seen a slip, and fails.

Results of 22 December 2026 on `25ae23b`, planet at 0.5 m and at 10,000 km. Both runs
passed all 49 cases:

| | At the origin | Far out |
| --- | --- | --- |
| Up direction, off the recorded | 0 | 1.6e-14 |
| Ground, off the recorded | 0 m | 0 m |
| Static pieces planned and measured, off the recorded | 0 m | 1.9e-9 m |
| Site in the table, off the recorded | 0 m | 1.1e-9 m |
| Centre in the table, off the recorded | 0 m | 0 m |
| Site, centre and 11 static grids after the reload | equal | equal |
| Pieces on arrival, off their places (`pieces-stand`) | 0.0000 m | 0.0000 m |
| Dumpsters after 180 ticks (`loose-pieces-rest`) | moved 0.04 to 0.05 m | the same |
| Truck in `held-parent`, held, then after 300 ticks | 0.004 m, 0.067 m | the same |
| Pin export, off the planet offset | 0.0006 m | the same |

**A slip is seen.** Three casts to `Vector3` were put in one at a time in a copy, and each
failed the far run:

| Cast | Failed |
| --- | --- |
| Planet centre in `PlanetTerrain` | `positions-precise`, by the up direction |
| Position in `PieceHandle` | 7 cases, the pieces up to 0.70 m off |
| Start of the ray in `SelectionWorld` | 4 cases, among them `live-selection` |

In the unit tests 37 such casts failed a test. One more, in the reference point of
`SupportColumns`, changes nothing, as the point cancels out. Known places where no test
would see a cast:

- a reserved site in the director's area count
- the travel point after a chance that said no, and the place kept for the landing
- the overlap of two pieces that lie on a slope
- the delivery range of a signal
- the distance travelled in the director's status, and the order of the cluster list

**How far a `double` goes.** Largest error of a position in the unit tests by distance on
each axis:

| Distance | Error |
| --- | --- |
| 10,000 km | 2.7e-9 m |
| 1 million km | 1.7e-7 m |
| 100 million km | 2.2e-5 m |
| 1 billion km | 2.9e-4 m |
| 4 billion km | 1.0e-3 m |

No decision changed at any of them. Directions pass the tests' limit of 1e-8 somewhere
between 90,000 km and 1 million km. The authoring tools refuse a ray beyond 100,000 km, a
fixed limit and not one of precision, so their tests with a ray count only in the first row.
The game itself was run only at 10,000 km here.

### Missing tests (phase 11a)

What a phase review had named as untested and a test can reach. The cases run in every
in-game run unless noted.

| Point | Case | Seen |
| --- | --- | --- |
| The session checks the owners of its themes | `owner-faction-found` | `ContentRegistry.OwnersChecked`, set by `OwnerCheck.Apply` |
| No placeholder prefab in the world | `placeholders-hold`, with a pool of other names (`internal` constructor) | The piece fails at once, with the reason |
| Repeat of a theme; no `Owner` in the Defaults, faction gone, theme not for the planet | `commands-spawn` | The Farm repeated from a record, three refusals |
| The director throws | `runner-block-budget`, through `ScrapyardSession.UpdateEngine` | The plan gets no sample in that tick and goes on in the next |
| Ground of a deleted planet | `director-spawns` | The world's origin from the tick after the close |
| A prefab that can't be read | `pieces-stand` | The job fails, one error line, no grid left; the next truck stands |
| A loose piece with no ground under it | `hold-lets-go`, a dumpster 300 m up | Held 60 ticks, at most 3 mm off between two updates, one warning, then 5.15 m lower after 60 more |
| A grid emptied by processing | `processing-clears`, the harvester without its wheel | Five of six grids come, each tracked under its own index |
| A pasted copy | `clusters-tracked` | Never tracked. Claiming or closing it leaves the cluster as it is |
| A grid merged into the cluster's | `clusters-tracked` | Without an owner nothing changes. With a player's block the cluster ends |
| The cluster's grid merged into a static one | `clusters-tracked` | The cluster ends, the surviving grid is not tracked |
| A split in the own-split window of a grid that lost no block | `split-custom-window` | Its tracking ends, as for any other split |

Two rules moved to `Engine` for unit tests, without a change: `Guard`, which writes an
error of the session's updates once and then holds it back, and `SavedTable.TextOf`, for a
`Scrapyard.Table` that is no text.

- **The throwing director is a function, not a world that throws,** other than the plan
  says: `Director.Update` catches what its world throws itself, so the session's catch is
  reached only by the call.
- **An unreadable prefab** is made by holding a use of its file and unloading the
  definition, as another mod could. `PrefabLoader` then refuses to load it.
- **Counter-test.** The core was broken in nine places at once, and eight of the breaks
  failed the new check meant for them. The ninth, the check for missing placeholders, was
  hidden by another break in the same case and failed its check in a second run. A third run
  did the same for the speed of a held piece and for a tracker that misses the close of a
  grid merged away. Not broken: the repeat of a theme, the three refusals, the ground of a
  deleted planet, which is the game's own answer, and the pasted copy. The tracker takes
  grids only from a piece's arrival, a split of its own or the loaded table, so for a copy
  there is no line to take out.

### A damaged cluster table (phase 11a)

`tools/Run-Tests.ps1 -DamagedTable` adds a third session. After the second one's graceful
stop the script cuts the saved `Scrapyard.Table` in half of the line in the middle of its
rows, writes `ScrapyardTestDamaged.txt` next to the result file and starts the server on that
world. The testing mod then runs `GameTestList.Damaged()`, listed under `[damaged]` in
`tools\InGameCases.txt`. Use it at the end of a phase and after a change to the tracking.

- `damaged-table` checks that the session has no live or ended cluster and no director, that
  `/sy clusters`, `/sy director` and `/sy help` answer, that the error report names the
  table, and that a save keeps the damaged text under `Scrapyard.Table.Unread` beside a new,
  empty table.
- The script expects exactly one error line about the table in that session and none
  elsewhere, `director: not started, …` in place of the start line, a clean stop, and both
  variables in the world saved by it.
- The saved table had only ended clusters by then, 65 of them in the first run. So the case
  shows that none is taken over, not what becomes of a live cluster's grids: they would stay
  in the world untracked, by reading.
- The third session's result takes the usual file. That of the first two is then in
  `ScrapyardTestResults.Sessions.txt` beside it.
- A stop of the second session that saved no table to damage fails the run, with the whole
  report. A third session that does not finish ends the run as `run failed`, and the output
  says that the first two did finish. The latter was tried with a case that never ends.
- The five passing runs with it took 272 to 293 s on the server.

### A world saved by Phase 10 (phase 11a)

The first session's cases of `8bedc7c`, the last commit of Phase 10, saved a world with four
live clusters and 59 ended ones. The build of `bc58b26` loaded copies of it twice on 22 December
2026. What had to come out was written down before. For the table and the cases all of it did,
and nothing else.

- **The shipped mods, no case** (`ScrapyardCore` in the world's mod list in place of the
  testing mod). After a graceful stop the saved table is the Phase 10 one, line for line,
  apart from the clock and one cluster. That cluster is the one `table-saved-first` makes
  for a grid that is in no world. It ended at the load, as it should. All 24 grids are
  still there, the static ones exactly where they were. The Farm's loose ones moved by
  up to 0.34 m, probably still settling: the save came 19 ticks after the Farm was placed.
- **The testing mod with the second session's cases** and the first session's notes. Five
  of the seven passed: the variable handed over, the Farm with all its grids, the
  half-placed cluster, the loot left alone after a load, and a new spawn, which took the
  next id of the Phase 10 table. Two failed because Phase 10 has no first half for them:
  `positions-reloaded` found no notes, and `settings-second` a settings file made just then.
- **In both** the settings file was created, equal to the template with nothing set, and
  signals were scanned. The game log has no error of the mods, the saved world no
  `Scrapyard.Table.Unread`, and the stop was clean. Torch logs one error of its own before
  the world loads, as in other runs here: `Fetching File Details failed`, from its Workshop
  query.
- The settings file lies under `Saves\SY Test`, the name of the session, and not in the
  world's folder `SYTest`. The run script gives both the same name since Phase 11.

This was a single check and is in no script. The table's text is still version 2, so a change
of that version needs it again.

### Player runs at the origin and far out (phase 11a)

Three runs on 23 December 2026, one account over loopback on `SY-Torch-Player`, with the
uploaded core `979c636`. What was seen on the client is Hendrik's report or a screenshot. The
commands are from the server log. Hendrik was asked to report only what differs from the
sheet. Server and client logged no Scrapyard error, and the client started no director and
loaded no content.

**Commands and the travel record** (run 1, director on):

| Check | Result |
| --- | --- |
| Distance in `/sy director` before leaving and after the rejoin | 3147 m both times. Nothing reported of "first attempt free" or "new to the director", which would mean an attempt given away |
| Remote control of a ship 1 to 2 km away, the body stays | Nothing reported. The sheet expects that the body counts |
| Just inside and just outside the planet's gravity | Nothing reported. The sheet expects a distance inside and "not on a planet" outside |
| `/sy theme` with an unknown id of 80, 320 and 720 characters | The server took the commands, nothing reported about the answers |
| `/sy theme` with an unknown id of 2800 characters | **No answer.** The message had 2827 bytes, over the limit of 2000, and the server dropped it |
| `/sy clusters` next to a silo just spawned | The server took the command, nothing reported about the answer |

- **A line over 1983 bytes gets no answer.** The server only writes it to its log. This was
  known from reading and has now happened with a real client. Hendrik decided to leave it, as
  such a line is an error in any case.
- **Not seen by a player:** an answer that was cut to fit. None of the three ids that got
  through is long enough for one. `CommandWire.Fit` has its unit tests, and the case in the
  game reached the full 2000 bytes.

**The same farm at the origin and 10,000 km out** (runs 2 and 3, seed 438662874, director
off). The far world is the near one, moved by the offset of `-FarPlanet`:

| | At the origin | Far out |
| --- | --- | --- |
| Signal marker and a GPS on the same place, from close by | both 12.7 m, on one point | both 20.2 m, on one point |
| Measure, dumpster from the water tower | X -6.73, Z -15.00 m | X -6.74, Z -15.00 m |
| Ground, water tower | slope 4.24°, low -0.47, high 0.53, bottom -0.97 m | the same |
| Loot, symbol off the centre of the container | 1.4 cm | 0.7 cm |

- **No far-out error was found.** Hendrik did not report any jumping or shaking of the marker or
  the boxes, which the sheet asked for.
- **The dumpster is loose** and settles by itself, so 1 cm in X is no sign of one.
- **The Measure box stands about 25 cm off the dumpster's sides, in both runs.** They are half
  blocks, and the box goes around whole block cells. The sheet had asked for 5 cm. Hendrik
  accepted it.
- **The Ground preview was not measured against the blocks.** It goes around whole block cells
  too, so it stands clear of the visible tower, in both runs. Nothing was reported about it.
- **Loot.** Hendrik confirmed that the symbol matches the container. The figures come from
  the two screenshots, which are from different angles. The camera was worked out from 14 and
  13 corners of the dumpster in them, which it meets within 3.4 pixels. One pixel is about 1
  cm there, so both figures mean "no difference found".
- **Not compared far out:** the marker's distance with `/sy clusters`. The command was sent
  only at the origin, where nothing was reported that differs.

The sheet, logs and screenshots are in `SY-Phase11a-Work\Task8\Rest`.

### Phase 11a closing

On 23 December 2026 all runs passed on `04349f4`, with a clean working tree. Its mods, tools and
tests are those of `522c681`. Only documents changed since.

| Run | Unit tests | In-game cases | Run ids |
| --- | --- | --- | --- |
| Full suite | 5273 passed | 50 passed | `2026-12-23T11:20:33.5206422Z`, `2026-12-23T11:24:09.0913241Z` |
| `-FarPlanet` | not repeated | 50 passed | `2026-12-23T11:24:38.9307181Z`, `2026-12-23T11:28:27.2706641Z` |
| `-DamagedTable` | not repeated | 50 passed, then `damaged-table` | `2026-12-23T11:29:08.1902393Z`, `2026-12-23T11:32:56.6562793Z`, `2026-12-23T11:33:30.6697616Z` |

Every graceful stop was clean. The only `Scrapyard: error:` line is the one the damaged table is
meant to cause. The logs and reports are in `SY-Phase11a-Work\Task9\evidence`.

A fresh Opus reviewer read the whole phase, built it and tried 25 breaks. 20 failed a test, and
none of the other five matters. Nothing had to be fixed in the code. Hendrik closed the phase on
23 December 2026.

### Phase 12 closing

On 26 December 2026 all runs passed on `2028a8f`, with a clean working tree. Its mods, tools and
tests are those of `cf08ffd`. Only documents changed since.

| Run | Unit tests | Result | Run ids |
| --- | --- | --- | --- |
| Full suite | 5694 passed, 105 of the conversion | 52 passed | `2026-12-26T08:01:57.3153201Z`, `2026-12-26T08:07:06.1272421Z` |
| `-FarPlanet` | not repeated | 52 passed | `2026-12-26T08:08:24.5743109Z`, `2026-12-26T08:13:33.6727611Z` |
| `-DamagedTable` | not repeated | 52 passed, then `damaged-table` | `2026-12-26T08:14:45.1364509Z`, `2026-12-26T08:19:51.6309837Z`, `2026-12-26T08:20:25.6063361Z` |
| Content check of the conversion, on `cf08ffd` | | Passed | `2026-12-26T00:40:46.1329321Z` |

The logs and reports are in `SY-Phase12-Part3-Work`: `Closing1`, `Closing1-FarPlanet`,
`Closing1-DamagedTable` and `Best1`.

A fresh Opus reviewer and then Fable read the whole of part 3. Neither found a fault in the code. Opus
also ran 5,554 random plans and 250 placement jobs with poses, yaws and lines mixed. They came out the
same at every budget, and each job took the site that a search by brute force found. The minor points were in documents and are corrected.

**Tried and dropped by Hendrik:** the pieces of a line that sink to meet their neighbours in height.
The steps stay as they are.
