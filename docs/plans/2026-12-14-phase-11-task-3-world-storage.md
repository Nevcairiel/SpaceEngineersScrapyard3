# Phase 11 Task 3 — Store and wire world settings

**Reviewed by Fable 5.2 and approved by Hendrik, 2026-12-14.** Based on `915924f`.
The revisions cover malformed XML scan time and ambiguous file opens.
Follow the [phase plan](2026-12-14-phase-11-authoring-and-settings.md#task-3--store-and-wire-world-settings)
and the [Task 2 catalogue](2026-12-14-phase-11-task-2-settings.md#catalogue-and-consumers).

## Outcome and scope

An admin can start a world once, edit `ScrapyardSettings.xml` while
the server is stopped and start again. The server applies the valid
overrides before it validates content. Missing fields take built-in
defaults. The XML stays portable across content lists and saves.
Only the admin file can supply world overrides. No world id, manifest
suggestions, new checkpoint variable or table format change.

All file reads happen during server startup, including on a local host.
Leave the current temporary director command and signal protocol alone.
Tasks 3a and 3b cover chat and help, Task 4 edits the file and Task 5
handles live signal changes. Retain `Logging.Debug` for Task 6, which
adds detailed logging. No file polling or reload command.

## Storage and failure handling

Use the [Task 1 findings](../Scrapyard-Implementation-Notes.md#phase-11-task-1-probe)
and the installed 01_211_019 implementation of `IMyUtilities`.
The storage path is relative to the game's saves root, under
`<session name>\Storage\<script assembly>\ScrapyardSettings.xml`.
The game substitutes a hyphen for a colon in the session name.
Use the game's path selection throughout the mod. Two save folders
with the same resulting name and assembly under one root share this
file. Use distinct session names for independent settings. Local core,
Workshop core and test assembly can use different folders. Back up
the file separately. After a rename, Save As, backup restore or change
of assembly, check the destination and copy it while stopped if needed.
A restore can leave a newer file in place.

1. Add a small adapter in `Game/Settings` using
   `FileExistsInWorldStorage`, `ReadBinaryFileInWorldStorage` and
   `WriteBinaryFileInWorldStorage` with the core's own type. Use the
   constant on `SettingsResolution`. Dispose each handle before the next
   operation. Write raw bytes without a length prefix. The game's text
   reader consumes a UTF-8 byte order mark. The binary API lets us
   remember it for later edits. Use the game's
   `SerializeFromXML<SettingsRoot>` as the existing reader's gate.
2. Keep the decision logic in `Engine/Settings` with supplied storage
   operations. Retain a session snapshot of the exact source bytes,
   decoded text, BOM state and `SettingsResolution`, including diagnostics,
   write eligibility and value origins. Record whether this load created
   the template. Keep the accepted file snapshot separate from the
   effective runtime values. Discard session state on unload.
3. Accept strict UTF-8 with or without one initial BOM. Strip that mark
   only for parsing. Preserve line endings, whitespace and comments.
   Reject invalid bytes and any XML declaration that specifies an
   encoding other than UTF-8 (case insensitive). Limit input to 64 KiB
   including the BOM. The Task 2 template is 8171 bytes. Read up to
   one extra byte and refuse oversized input before parsing.

   Bound scanning work independently. In `WorldSettingsReader` use a
   forward-only pass for root detection and token boundaries. Bypass
   `ContentFileReader.RootName` for settings because its replacement
   regex scans the whole document. Replace unanchored token searches
   with a cursor that consumes each tag or delimited section once and
   rejects an unterminated section at its first opener. Respect quoted
   attributes. Check the entire tail even if the serializer stops at
   the root. Preserve Task 2's diagnostic order, XML gate and scalar
   rules. Keep the content-file reader unchanged.
4. `FileExistsInWorldStorage` uses `File.Exists`, which can report false
   on errors. Attempt a binary read even after false. Load any file
   opened successfully. Allow creation only after an initial false,
   `FileNotFoundException` **opening** the reader and a final false
   immediately before writing. If the last check sees a file, read it
   once and never create on that path. After any positive check or
   successful open, all read failures block creation.

   Write `SettingsTemplate.Render()` once as
   UTF-8 without BOM, LF only. Close, read back, compare all bytes and
   pass the verified text through the normal reader. Keep that verified
   snapshot for Task 4. Opening the game's writer truncates immediately.
   In the installed game `MyClassicFileProvider.Open` also calls
   `File.Exists` and returns null for open errors. The API can turn
   that into the same exception as a missing file. These checks cannot
   distinguish a persistently hidden file or prevent a simultaneous
   external write. The ModAPI has no atomic create-if-absent operation.
5. If any other storage operation, decoding or verification fails, or
   the parser throws unexpectedly, use fresh defaults, mark writes
   unsafe and report the failed operation and a remedy once. Keep the
   exception type in the server log. For an empty file, advise restoring
   a backup or removing the empty file while stopped to regenerate on
   next load. Do not retry a write, delete a partial file or overwrite
   it on a later launch. An existing empty,
   malformed or unsupported-version file stays intact. Preserve Task 2's
   per-field, pair and whole-file rules, including `CanWrite`.
   No automatic recovery from another file here. Task 4 owns backups
   and recovery for chat edits.

## Session and services

In `ScrapyardSession.LoadData`, keep the remote-client return before
all storage work. Load settings before `ContentLoader.Load`. Emit a
short load or creation line with the filename and count of effective
world overrides. Log settings messages once in catalogue/reader order
and retain them separately from the content summary for Task 6.
Avoid absolute paths and raw exception text in admin diagnostics.
Keep owner checks in `BeforeStart` after factions exist. Keep the
existing engine startup and teardown guards. A bad settings file alone
must leave the engine usable.

Use a fresh `WorldSettings` per load. Pass the relevant typed object or
scalar to each service. Keep existing constants as defaults for callers
that supply no overrides. No mutable global settings or second table of
defaults. The following covers all 32 catalogue entries.

| Consumer | Application at startup |
| --- | --- |
| Content and placement | Pass `StaticBurial` through `ContentLoader.Load` and `ContentValidator.Run`. Store the selected minimum with each measured structure as derived runtime data, initialized to the existing default for hand-built structures. Use that same value for the small-grid depth check and `PieceStand.At` on both director and manual plans. Preserve offsets, slope logic, dynamic placement and the fixed 100000 sample limit per piece. Keep burial out of structure XML, content origins and `/sy show`. |
| Director | Pass the resolved `DirectorSettings` to `Director` and use its clearance for `GridsCheck`. The director constructs `PlayersCheck` and `ClustersCheck` from that object. Keep one spawn in flight. Set the initial enabled state before the first update and startup log. An off director still exists and can be turned on temporarily. An unreadable table still prevents startup. Remove the second call to `Warnings()` from the session. |
| Planning and spawning | Give `SpawnRunner` the configured sample and block budgets and timeout. Use the runner's sample limit in `UpdateEngine` for the director and in the exception path. With no runner use the built-in sample limit. The runner deducts work already done, so manual plans only get the remainder. Preserve the existing last-spot overrun and job order. Keep block accounting shared across jobs. Pass the timeout to each `SpawnJob` and preserve its strict greater-than test. |
| Tracking | Give `ClusterTracker` the ended memory and split window. Pass the memory to `ClusterTable.Tick` so fresh, restored and fallback tables follow the same rule. Forget rows strictly older than the limit. No changes to `TableText` or the checkpoint. |
| Loot | Pass the resolved `LootSettings` to `LootQueue` and the same split window used by the tracker. Preserve the inclusive delay, placement checks and zero container budget behaviour. |
| Signals | Use the same `SignalSettings` in the server's `SignalLink` and `SignalScan`. Discovery continues when signals or the director are off. Keep the remote client dependent on the server's replies. No HUD or wire change. |
| Logging | Resolve and retain `Debug` and its source. Detailed output follows in Task 6. |

## Verification

### Automated coverage

- Under `projects/ScrapyardUnitTests`, use in-memory storage with
  operation counts and injected failures. Cover absence, a file appearing
  on recheck, exact template bytes, creation once across two loads,
  verified snapshot, wrong or partial readback and each storage failure.
  Assert safe defaults, a useful error, no retry and no writes to
  existing files. Include empty, whitespace, malformed, newer, mixed
  valid and invalid fields, pair fallback, BOM-only, invalid UTF-8,
  UTF-16, non-ASCII comments, CRLF and both sides of the byte limit.
  Check explicit defaults, independent loads and the debug flag.
  Simulate false existence with a successful open, a failed open after
  true, a failed read after open, and errors at both existence checks.
  Assert no writer opens in any of these cases.
- Time rejection of a 64 KiB document with repeated unterminated
  comment openers after a valid root. Include malformed leading markup
  and processing instructions. Allow two seconds per case after warmup.
  Require a whole-file error and blocked writes. Check valid trailing
  comments, declared UTF-8, a conflicting declaration and an exact-limit
  valid document as controls.
- Exercise non-default values in the consumers. Prove a changed
  small-grid warning and matching bottom height for a static structure,
  plus the unchanged dynamic case. Check initial director off, temporary
  on and a fresh load, captured clearance boundaries and one copy of
  director warnings. Use real planning, spawning and tracking paths
  where they exist in the game suite. Include a small shared sample
  budget, director failure, block limits, timeout at and past its limit,
  ended memory after a table round trip, split and loot at the same
  boundary, zero loot budget, enabled registration, changed display
  settings and discovery with signals off. Keep the existing default
  plan, random sequence, table and budget assertions intact.
- Audit references to the old constants and service constructors. Check
  arithmetic at the catalogue's allowed extremes, including the last
  indivisible unit of work. Keep counters used to enforce budgets from
  wrapping when work passes an int limit. Preserve normal work order.
  Run the build, unit tests and mod analyzer before the server tests.

### Two-start regression suite

Use the existing test mod and its linked core. In `tools/Run-Tests.ps1`
set the session name in both **disposable copies** of the world XML to
`SYTest`, matching the runner's freshly replaced world folder. Verify
the substitutions. This isolates each run inside the existing disposable
world and leaves the old `SY Test` storage alone. Keep the real save,
restart and handover checks, both case lists and all log checks including
the one director-on line per start. Fail either session on unexpected
settings warnings or errors, including those from director validation.

1. Register `settings-first` and `settings-second` in `GameTestList.cs`
   and `tools/InGameCases.txt` in their respective sessions. First assert
   the live session created a byte-exact template, no overrides or
   diagnostics, default director and runner settings and default signal
   state. Use read-only access to the actual session where needed.
2. With the first process stopped and its save verified, the runner
   checks the generated file under
   `SYTest\Storage\ScrapyardTests_ScrapyardTests` and stages a known
   UTF-8 BOM fixture there for the second start. Require a first-case
   pass and the expected first-use file before replacing it. Use
   `Director.MinGridClearance=321` and `Spawn.SamplesPerTick=497`,
   plus a non-ASCII comment. Keep the fixture in
   `tests/settings/SecondStart.xml` with `-text` in `.gitattributes`
   to preserve its bytes. Keep the director on. No production test
   switch and no edits to checked-in worlds or sources during a run.
3. On restart check the retained BOM, exact input, two world origins
   and built-in origins for omitted settings. Check the real director's
   settings, the clearance captured by its actual `GridsCheck` and
   the runner's sample limit, plus the default player distance
   and block budget. Verify the fixture remained byte-identical.
   The original 38 cases must still pass.
4. Run `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590` on
   `SY-Torch-DevServer`. Keep output, the report and matching run id,
   both starts' Keen lines, settings fixtures and hashes under
   `SY-Phase11-Work\Task3`. Baseline is 3017 unit tests and 33 + 5
   Torch cases. Treat missing proof or a settings error as a failure.

### Standalone core and portability

Use disposable offline dev-server copies and the local core assembly
`ScrapyardCore_Scrapyard` without the testing mod. Use unused names
and verify the loaded world and assembly each start. Keep a separate
record of these checks outside the suite. Save and restore the dev
configuration byte for byte around these launches, stop only processes
started for the checks and leave the server stopped.

- Start A with the example and add-on. Confirm creation under its session
  name and default director on. While stopped, activate only
  `Director.Enabled=false` in that template. Start another save folder
  with A's session name. Expect one override, director off, unchanged
  bytes and no separate file under the second folder.
- Give a different session name B to an independent save with the
  example alone. Verify a fresh default file and director on, then
  copy A's entire edited XML over that disposable template while stopped.
  Restart B. Expect the same one override and director off with the
  different content list. Compare hashes and check an omitted default
  through the same resolution in automated tests.
- On a disposable copy try an unreadable file and a partially invalid
  one. Confirm a diagnostic, default startup for the first, the valid
  override still in force for the second and unchanged bytes for both.
  Keep paths, file hashes, relevant log excerpts and restore checks.
  No Workshop upload, player server or personal save is needed.

## Delivery

Obtain Fable 5.2's plan review and Hendrik's approval, then commit the
plan on `master` before implementation. Update implementation notes,
design, phase plan, roadmap and handoff with the storage behaviour,
limits, evidence and next task. Run `git diff --check` and check LF.
Supply the tested changes and evidence for independent result review.
After approval commit code and tests, then documents separately.
No push.
