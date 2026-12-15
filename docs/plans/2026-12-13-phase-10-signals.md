# Phase 10 — Signals

The plans for Tasks 1–4 were approved on 2026-12-13. The experiment has
run in single player and on the dedicated server. Task 5 was approved on 2026-12-14.
Hendrik authorized Task 6 execution following independent plan review
and approved the reviewed result on 2026-12-14. After the Task 7 and
whole-phase reviews, Hendrik approved the camera amendment, Task 7
result and Phase 10 closeout on 2026-12-14.

The [solo results](../Scrapyard-Implementation-Notes.md#phase-10-task-7--solo-acceptance)
and [current handoff](2026-12-15-phase-11-handoff.md#open-player-checks)
record the player checks and remaining gaps.

**Goal.** A player joins a dedicated server, sees a signal at the centre of a
cluster, approaches it and discovers it for everyone. It stays gone through a
reconnect and a save and reload. The same display works in single player and on
a local host. The server decides what exists. The client draws an icon, label
and distance without touching the player's GPS list.

Read the design §4.2, §5.1–2, §8, §8a, §9, §10 and §13a, the implementation notes
under *HUD markers*, *Marker sync*, *Admin commands*, *Persistence* and *Testing
and tooling*, the roadmap's phase 10 points and the
[code and game constraints](2026-12-15-phase-11-handoff.md#code-and-game-constraints).

## How we work

Codex plans, implements, checks and fixes each task and updates the documents.
Fable independently reviews each task's plan before implementation, its result
after Codex's checks, and the whole phase. A re-check gets a fresh review.
Hendrik approves each step, including the plan before work begins. Keep the
handoff's commit and review rules otherwise. No push without a request.

Keep the mod in C# 6, with pure logic in `Engine` and game calls in `Game`.
Check each game call against the installed binaries. Record what was read and
what actually ran separately in the notes. Guard callbacks, updates, drawing
and teardown. No game state on workers. Use LF throughout.

For each implementation task run `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590`.
Require a clean build, unit tests and both Torch sessions ending in `RESULT: passed`.
Keep the unattended world playerless. Register new cases in both `GameTestList`
and `tools/InGameCases.txt`. No changes to files during a run. A reviewer's
experiments belong in a copy. For Fable's review retain the command output,
including the final result, the actual `ScrapyardTestResults.txt` with its
`RUN` id and timestamped Keen log excerpts for both starts. The second session
replaces the first report and carries over its case results.

## Task 1 — Prove the display and the path to a player

**Test setup decided by Hendrik.** Hands-on play with the stock client and a
dedicated server. Use **Unlisted** for every phase 10 Workshop test item from
its first upload, including the probe and later the core and example content.
No client automation plugin.
Keep this run separate from the unattended suite. The earlier postponement of
the admin versus ordinary player test does not postpone this run.

**Why it needs a separate world.** The current `SYTest` is offline. Its
`ScrapyardTests` component starts the suite automatically on the server and
exits on a remote client. The run script replaces its save and stops the server.
`ScrapyardTestHost` lets the server load local mods and filters the announced
list. The world sent at join carries the session's mods in its checkpoint.
The stock client checks that list and refuses a local item before downloading.
Read locally during planning, no join tried — `LocalModsPatch`,
`MyMultiplayerServerBase.OnWorldRequest`, `MySession.GetWorld/GetCheckpoint`,
`MySessionLoader.LoadMultiplayerSession` and `MyWorkshop.CheckLocalModsAllowed`.

### Deliverables and setup

- Keep a standalone `tests/probes/ScrapyardSignalProbe` in the repository with its own
  C# 6 project in the solution, using the core's MDK references and analyzer.
  No links to core scripts, no shipping changes, no example edits and no suite
  runner in the probe. Retain the probe, project, run recipe and findings.
  Run the full suite before committing. Check the probe separately in play.
- Publish only a staged copy of the probe's scripts and definitions outside
  the checkout. Include a `modinfo.sbmi` ignore rule in the probe change
  and keep the publisher's metadata with the staged copy for updates. Confirm
  the staged file list and target item with Hendrik before upload.
- Codex prepares a separate Torch install under
  `D:\Modding\SpaceEngineers\SY-Torch-Player` with its own `Torch.cfg`,
  `InstancePath` pointing to its own `Instance`, and separate `Logs`. Use a
  disposable creative world authored by Codex at
  `Instance\Saves\SYSignals` with a spawn point,
  a cockpit and a camera block. Set `LoadWorld` to that save and
  `IgnoreLastSession` true. Keep the suite and player server mutually exclusive.
  Never run `Run-Tests.ps1` against this install.
- For a same-PC join, plan `OnlineMode=PUBLIC` in the dedicated config and
  world, `MaxPlayers=2`, Steam port 8767 and game port 27017. Restrict access
  to the test player by binding to loopback and setting a server password.
  Verify the bind and connectivity before play. If loopback fails, diagnose
  it before changing network exposure. No port forwarding. Launch from the
  player root with `Torch.Server.exe -autostart -nogui -noupdate`, without
  `-testplugin`. Use only the probe's Workshop id in the world. Check all
  checkpoint entries for a nonzero published id.
- Match game versions on both sides before each run. Record the loaded world,
  Workshop id, build tag on each side and first successful request per join.
  A stale package, failed download or missing script is a setup failure.

### Workshop access

**Persistent test items.** Use the [test item registry](../../tools/WorkshopTestItems.json)
for all future testing. These are separate from release items. Reuse
the probe unchanged for Task 6. Give the core and example one Unlisted
test item each and update those same ids on later runs. A null id
means no id recorded here. Check the publisher's record and the owner's
items before any creation. Never create a replacement automatically.
Keep ids as decimal strings. Record each allocated id immediately in
the publisher's persistent state outside the package and here, including
if submission fails. Confirm the item, owner, app, visibility and
staged files before updating. Keep this registry outside all uploads.

Anyone with the link can access an Unlisted item. Steam omits it from global
searches ([Steam's visibility rules](https://partner.steamgames.com/doc/api/ISteamRemoteStorage#ERemoteStoragePublishedFileVisibility)).
Keep server configuration, logs and credentials out of every package.

**Do not use the game's Mods screen to publish.** In the installed build,
`MyGuiScreenMods` passes `MyPublishedFileVisibility.Public` to `PublishModAsync`
(read during planning). Keep the stock client for play. Use a publisher that
explicitly supports Unlisted on the first submission. Check
[SteamCMD's Workshop configuration](https://partner.steamgames.com/doc/features/workshop/implementation)
first, including support for the mod tag and visibility value 3. If support
is uncertain, use the [Steam Workshop API](https://partner.steamgames.com/doc/api/ISteamUGC#SetItemVisibility)
with explicit Unlisted visibility and check success before submitting.
If no available tool can guarantee Unlisted on first submission, stop before
uploading and ask Hendrik. Never publish at another visibility first.
Verify visibility and item id after every upload. Hendrik approved the
three-script probe package on 2026-12-13. The first submission was verified
as [Unlisted item 3855806580](https://steamcommunity.com/sharedfiles/filedetails/?id=3855806580).

The local publishing helper uses Steamworks.NET. Running it with no arguments
only checks the three staged scripts against their hashes. Steam's
[creation and submission sequence](https://partner.steamgames.com/doc/features/workshop/implementation)
allocates an id before it accepts visibility and content. The API does not
specify the empty item's default visibility. The helper requires a successful
Unlisted setting before submitting any content, then checks the owner, app,
id, title, mod tag and visibility. Keep `probe-id.txt` outside the staged folder.

After a timeout, do not repeat creation. Check the recorded id against
Hendrik's Workshop items. An empty id file means creation was attempted
without a recorded result. Resolve it before proceeding. Use `verify` for a
completed item. With approval, `update-unlisted-probe` reuses a verified
item and `resume-empty-probe` handles an owned, empty item with no title.
Refresh the expected hashes and inspect the staged files again after edits.

The installed dedicated server signs in anonymously. Verify that the clean
player server and stock client both download the item by id through Steam
and load the same build. Check the client is using the Workshop copy even
when local development folders exist. Record download or version failures
separately from probe results.

The first run needs one player. Before scheduling the two-player run, confirm
a second Steam account and an agreed connection path. A second PC cannot
reach the loopback address. Workshop visibility does not grant server access.

### What the probe does

Check screen-space drawing, viewport, camera, HUD state, sender lookup,
message dispatch, registration and unload in the installed game. Use a stock
material and font, a separate channel and local chat prefix `/syprobe`. Keep
`/sy` unchanged. The client registers first, then automatically asks for the
current point with a fresh connection nonce. The server targets the sender.
If the character is missing, log the wait and retry every 120 ticks for up
to 30 attempts. Allow a manual retry with `/syprobe show` after spawning.
Count a new join once per nonce. Keep the label stable across retries.

Use the character's position on the server and the character's forward
direction for the initial point. On `show`, take the camera's forward direction
from the probe client, require finite components and a squared length strictly
between 0.99 and 1.01, then normalise it before placing the point 5 km
ahead. Hold that world point fixed during
the size and chunk checks. Only the probe accepts this direction. Use
only bounded test requests and fixed responses. Record tick, request,
sequence, sizes, callback order and byte comparison on each side. Never log
the nonce or password. Handle unload and ignore late callbacks.

### Hands-on recipe

**Current setup, 2026-12-13.** The offline save is `SYSignals Local`.
Both worlds use a copy of the game's Lone Survivor creative template with
a camera named `SY Camera` on the platform. Hendrik's single-player run
confirmed the display, with a second load in the same process. See the
[measurements](../Scrapyard-Implementation-Notes.md#phase-10-task-1--standalone-signal-probe).
The dedicated save names the Workshop item in the checkpoint and world
configuration. The live player server loaded the correct save and Workshop
path, registered `probe-02` on tick 1 and bound the game port to loopback.
The stock client joined, loaded the Workshop copy, received the first point
after two retries and applied the large, split and empty sets. All three
scripts match across staging, the local mod and both Workshop downloads.
Hendrik confirmed the marker at the crosshair and the same position after
the updates. The dedicated split completed off screen. The client drew the
updated label when the point came back into view.
Reconnect to the running server succeeded. The server was stopped after
the test.

Hendrik plays on the stock client. Codex prepares the worlds, runs the server,
reads the logs and records the results. Before upload, try steps 1–4 in a
disposable local world with a standalone copy of the staged probe in the
game's Mods folder. After upload, repeat with the Workshop item on the
dedicated server via Direct Connect to `127.0.0.1:27017`. Record the source
and build tag for each run. Repeat the local pass if the probe changes.

1. Spawn within the first minute if possible. Pick the platform's medical
   room if offered a choice. Check the automatic response. After 30 attempts
   the probe stops asking. If that happens before spawning, record a manual
   retry with `/syprobe show` separately. In first person, stand still,
   look level and type `/syprobe show`. Check one centred icon, the join's
   label, colour and distance. Turn past the screen edge and behind the point,
   turn back, then move. Check clipping, fixed position and changing distance.
2. Cycle the HUD. Expect full and light to show the marker and minimal to hide
   it. Check a second resolution or aspect ratio. Record the actual behaviour
   in third person, cockpit, camera view, terminal, pause menu, without a
   character and after respawn. Note where the game hides its own markers.
   The notes identify HUD visibility states that the mod cannot query.
3. Type `/syprobe large` for one reliable 4 KiB test message, then
   `/syprobe split` for two chunks 60 ticks apart. Check the received bytes
   and the indicated label after each. The split label appears only after
   both chunks. Type `/syprobe clear` while stationary. Confirm the empty
   set clears the display. On the host, check request dispatch through the
   game, direct local decoding of the reply and one display update per set.
   Only the dedicated run tests a reply across the network.
4. Leave and reload in the same process. Check one fresh handshake and no
   callbacks from the old session. On the dedicated run reconnect without
   restarting the server and check that only the new join label appears.
5. Hendrik reports the visible results by step, with a screenshot of the
   marker in each environment and screenshots for discrepancies.
   Codex matches those observations to the current run in
   `%AppData%\SpaceEngineers\SpaceEngineers_*.log` and the player server's
   `Logs\Keen-*.log`. Record timings, limits and failures in the notes.
   Revise the later tasks from this evidence and submit them for review.

**Result.** Proceed with the custom HUD. The local host dispatched the request
synchronously and decoded the reply directly. The dedicated client received
the reliable 4096-byte reply and assembled the two 2048-byte parts once.
The [implementation notes](../Scrapyard-Implementation-Notes.md#phase-10-task-1--standalone-signal-probe)
record the observations and the remaining limits. Only single player
exercised the HUD cycle. Neither run confirmed clearing by eye. Start
Task 6 with the outstanding display checks listed below. There is no GPS
fallback.

## Task 2 — Signal configuration

The gameplay decisions below come from Hendrik. The implementation and
validation details are proposed for review. This task ends with resolved
content and world defaults in the engine. A loaded theme can describe a
signal before any cluster exists.

### Behaviour

**Content.** A theme and its content mod's `Defaults` can set just three
optional attributes on `Signal`. `Enabled` controls participation, `Label`
is the name players see and `Colour` colours the marker.

```xml
<Signal Enabled="true" Label="Salvage" Colour="#FFC341" />
```

**World settings.** The admin controls the global switch, visible range,
discovery range, interval between appearances and visible duration. These
apply uniformly to all themes. Content cannot override or suggest values
for them. Use defaults in code in phase 10 and expose them in the phase 11
world settings file. This narrows the per-theme settings in §8a and §9.

**Signals default to on for themes and off for the world.** A theme that
omits the signal setting inherits its content mod's defaults. If neither
specifies whether signals are enabled, the theme allows them.

The world admin controls a separate switch for signals across Scrapyard.
It defaults to off. Content cannot turn it on. With the switch on, only
themes that allow signals produce them. This switch does not disable
spawning or change the director's settings.

**Invalid signal values.** Resolve each of the three attributes independently.
The Phase 11 decision keeps theme values in content XML. Use the first
valid value from the theme, its content mod's defaults and finally the
built-in default. Skip omitted
values silently. For an invalid value, log a warning naming the source and
field, then continue down that list. Keep the theme and its other valid
settings. The global admin switch still applies and defaults to off.

For example, a theme with a valid label and an invalid colour keeps its
label. Use the mod's default colour, falling back to amber if necessary.
An invalid `Enabled="False"` or `Enabled="0"` inherits in the same way.
That can resolve to true if no valid setting disables the theme. The
world switch must still be on before a signal can appear.

**Default label.** Use `Salvage` when no layer supplies a valid label.

**Default colour.** Keep the probe's amber (`#FFC341`) for now. Use it for
the icon, label and distance.

**Timing.** Show the entire marker for 3 seconds every 15 seconds. Draw
nothing for the remaining 12 seconds, including the text shadow.

**Visibility.** The default visible range is 8 km. A signal can repeat
indefinitely while the player is in range and the cluster remains eligible.
Leaving range hides it for that player. Returning brings it back if the
cluster is still eligible.
Use the tracker's existing rules (§5.1) for claims. A partial claim leaves
the cluster live while another grid still counts. Once the cluster ends,
its signal disappears for everyone.

**Discovery.** Keep permanent discovery for everyone, even if the cluster
is unclaimed. When any player comes within 2 km of the nearest edge,
including exactly 2 km, the server clears the signal. Leaving the area,
reconnecting or reloading the save cannot restore it. Use 2 km as the
default discovery range independently of `MinSpawnDistance`, which stays
at 2.5 km. This revises the linked defaults in design §5.2 and §8a.

Hendrik chose to keep standalone `/sy structure` spawns silent. This also
applies when `/sy repeat` repeats a standalone structure. A cluster with
no theme gets no signal, even if the anchor mod enables signals in its
defaults. Its loot still uses those defaults as in phase 9.

### Implementation

1. **Read the three optional attributes.** Keep content schema version 1.
   In `Engine/Content/Xml/ThemeXml.cs` give `SignalXml` three string
   attributes. Both `DefaultsXml` and `ThemeXml` already accept the element.
   List the same attributes in `KnownNames`, remove `NotYet` from `Signal`
   and leave `Settings` alone. An absent element and `<Signal />` both
   inherit everything. No new element on structures, profiles or slots.
2. **Keep mistakes local to the signal.** Today `UnknownNameScan` can mark
   a whole theme as bad. With `Defaults` this can take out a whole mod.
   Limit the following handling to a recognised `Signal` directly inside
   `Defaults` or `Theme`.

   - Warn on an unknown attribute, unexpected text or child element.
     Ignore only that input, skipping any child's subtree, including a
     child with its own namespace. Preserve recognised attributes, even
     an explicit false. Include source context and line where available.
     Check the namespace branch first because it runs before the usual
     child check. A `Signal` with its own nonempty default namespace
     gets a warning and is skipped without counting it as a sibling.
   - Only a duplicate recognised `Signal` may put the enclosing definition's
     `Signal[0]` path in the file's unknown-name set. None of the warnings
     above may add that path or mark the parent bad. For a duplicate,
     replace the generic error with a dedicated warning that all three
     fields inherit at this level. Bypass `Cost` for these signal warnings.
     Isolate the duplicate path using `LeftOutOnTheirOwn` and check it
     explicitly in the builder. Never rely on which copy the reader kept.
   - Preserve the ordinary rules for a misspelled element name outside
     the signal, a misplaced element, errors on the parent and XML the
     serializer cannot read. A `Theme Mode="Extend"` can only add slots.
     Include `<Signal>` with the forbidden settings in `AddTheme`, as for
     `<Conditions>`. A recognised `Signal` there rejects the extension,
     even if empty. Keep the base theme in both same-mod and external
     cases. The builder counts the rejected extension and returns before
     adding it to `ModContent.Themes`. The later `ValueResolver` rule for
     an extension that fails resolution never sees this extension.
3. **Parse once per declaration.** Add a small signal reader to the partial
   `DefinitionBuilder`. Call it from `ReadDefaults` and the non-extension
   branch of `AddTheme`, using their `Where` and source paths. Keep optional
   typed values in `ModDefaults` and `RawTheme` (`bool?`, string, and a
   nullable packed RGB integer). Null means inherit. Use `ContentLog.Warning`
   once per bad field at its source, even if several themes inherit from it.
   Identify the attribute and expected format without echoing long input.
   An invalid value leaves just that field unset. It must not change the
   builder's success flag, error count or disabled count.

   | Attribute | Proposed accepted input | Built-in |
   | --- | --- | --- |
   | `Enabled` | Exactly `true` or `false`, matching the content grammar. Avoid the error emitted by `ValueParser.Bool` on failure. | `true` |
   | `Label` | Single line, at most 64 UTF-8 bytes after `Trim()`. Preserve internal spaces and case. | `Salvage` |
   | `Colour` | A leading `#` and exactly six ASCII hex digits, either case. Store red in the high byte of the 24-bit value. | `#FFC341` |

   Validate the decoded label before trimming. Reject C0, DEL and C1
   controls (`char.IsControl`), line and paragraph separators U+2028 and
   U+2029, zero-width space U+200B and bidirectional overrides U+202D and
   U+202E. Leave other format characters alone. After trimming, reject
   empty text (including only non-breaking spaces) or an overlong label.
   Fall back for that field without truncating.

   The unit-test XML reader converts literal attribute tabs and newlines
   to spaces. References `&#9;`, `&#10;` and `&#13;` survive as controls and
   trigger field fallback. Invalid XML such as `&#0;` or `&#x1F;` fails at
   file read, before field validation. Check the game reader separately.
4. **Resolve content without consulting the world.** In the non-extension
   branch of `ValueResolver.Theme`, assign a complete `ThemeDef.Signal`
   from the theme, its defining mod's defaults and the built-ins, per field.
   Initialise the field on `ThemeDef` with a fresh signal object carrying
   the built-ins so direct construction works before resolution. Use the
   same built-ins when resolving. Keep a disabled theme's resolved label
   and colour. One theme must never mutate another's defaults. Neither the
   anchor's mod nor an add-on contributing slots supplies signal values.
   Do not add a signal to `StructureDef` or change the loot path.
5. **Keep one set of world settings.** Add `Engine/Signals/SignalSettings`
   alongside the existing pattern for `LootSettings`. Use a per-world
   instance with the switch off, distances in metres (8000 and 2000),
   interval in seconds (15) and visible duration in seconds (3).
   Provide a pure eligibility check for the current theme. It requires
   the world switch, a non-null theme and the theme's resolved enable flag.
   Keep range, timing and the global switch out of `ThemeDef`. The future
   settings reader will supply overrides before eligibility is checked.
   No maximum lifetime. Do not link discovery to `MinSpawnDistance`.

Task 3 will persist discovery. Later tasks handle
discovery, players, networking and drawing. Lead sites stay silent when
introduced. Keep the world file, admin override parser and live settings
changes out of Task 2. No changes to the probe, example mods or Workshop.

### Checks and completion

- Add content tests using the real load pipeline for omitted and empty
  elements, each partial override, two themes sharing defaults, disabled
  defaults with explicit re-enabling, and invalid fields at either or both
  levels. Include valid neighbours, one warning for a bad shared default,
  no errors or lost content, and strict rejection of unrelated errors.
  Exercise both the manifest and a listed content file.
- Test lowercase booleans and invalid spellings, empty values, label
  whitespace, escaped controls, the specified format characters, malformed
  XML references, non-ASCII text at and over the byte limit,
  mixed-case hex, black, wrong lengths, missing `#` and non-hex digits.
  Test a cross-mod anchor, an extension adding slots and forbidden settings
  on same-mod and external extensions. In `ExtendThemeMayOnlyHoldSlots`
  include `<Signal />`. Through the full pipeline check that the rejected
  extension adds no slots and the base survives for both local id spellings
  and for an add-on.
- Cover scanner paths for typos, text, namespaces, duplicate elements and
  nested `Range`, including a valid sibling theme. Verify content cannot
  set world ranges or timing. Preserve the existing schema parity tests.
  Replace `SignalIsAcceptedAndIgnoredUntilItIsBuilt` with assertions about
  the two inputs it covers. The old `Colour="red"` and nested range must
  leave the valid label intact.
- Load duplicate signals under `Defaults` end to end. Require a warning,
  zero errors, no lost content and all three built-ins. Repeat under a
  theme with distinct mod defaults. Check that `<Signal Label="X"><Range
  xmlns="u" /></Signal>` keeps `X`. A foreign `<Signal xmlns="u"
  Enabled="false" />` followed by `<Signal Label="A" />` reads only
  `A` without a duplicate. On an extension the foreign element alone
  leaves `xml.Signal` null and the slots usable. Adding a recognised
  sibling triggers the normal forbidden-setting error.
- In the complete fixture, use all three attributes across defaults and
  Farm, with a non-default colour and a partial override. Inspect the
  registry dump against the authored data, including all three themes.
  Update `Complete/Expected.txt` and `CompleteContentTests`. Expect one
  warning for `Settings`, zero errors and zero disabled definitions.
  Keep the checks for every schema name and every public field.
- Verify that `new ThemeDef()` starts enabled with `Salvage` and amber
  and that two instances do not share mutable signal state.
  Test the world defaults and eligibility matrix, including a null theme,
  both switch states, a disabled theme, independent settings instances and
  an unchanged discovery range when the director's minimum changes.
- Extend the existing Torch case `content-files-readable` in
  `ContentFilesTest` with an inline manifest. Use `GameContentFiles.FromXml`
  to verify raw signal attributes under both defaults and a theme, an
  omitted field, and a bad value that must reach validation as text.
  Compare the raw labels for `&#10;`, a literal newline and a non-ASCII
  label such as `Épave` with the unit reader. Resolve any difference
  before relying on normalisation.
  Keep the existing checks. No new case name or player session is needed.
- Run the full suite and retain the evidence described under *How we work*.
  Inspect the fixture diff and update implementation notes. In the
  documents commit align design §4.2 (theme and defaults), §5.2 (separate
  discovery distance), §8a (8 km visibility, 2 km discovery, timing and
  no lifetime) and §9 (admin settings). Distinguish built configuration
  from later gameplay. Submit the result to Fable. Review findings and
  Hendrik's approval precede the two commits.

## Task 3 — Persist discovery

**Decision.** Hendrik chose one boolean, `Discovered`, on each live
cluster. It starts false. Once any player discovers that cluster, it
stays true for the rest of the record's life, including across saves.
Discovery is shared by all players. There is no separate signal list,
per-player history, saved eligibility, timer, label or colour.

**Scope.** This task stores the flag. Task 4 sets it from proximity even
when the world or theme has signals off. Only an undiscovered live cluster
with a current theme allowed by the current world settings can broadcast.
Enabling signals later can therefore reveal existing unvisited clusters.
Standalone structures, missing themes and disabled themes stay silent.
Reading and writing the flag never needs a content lookup. Keep proximity,
networking, drawing and settings changes out of this task.

### Save format and compatibility

Hendrik chose to skip migration of unreleased development saves. This
supersedes the older-reader requirement for this change in the phase 9
handoff, roadmap and design §8. The content XML schema stays at version 1.

1. Add `public bool Discovered` to `Engine/Tracking/ClusterRecord.cs`.
   The existing `ClusterTable.Open` creates a fresh record when the anchor
   arrives. Opening an already live id returns that same record without
   resetting it. A new spawn, including a repeat with a new id, starts
   undiscovered. Preserve the flag through placement, claims, grid loss
   and load reconciliation while the record survives. A discarded or
   ended record leaves no discovery history on `EndedCluster`.
2. In `TableText.cs` raise `Version` to 2 and update the format comment.
   Append `|0` or `|1` after `OnlyUnownable` on every `cluster` line. The
   header is `scrapyard-table|2`. Keep the clock, grids, ended entries,
   escaping, invariant numbers and line endings unchanged. For example,
   this record is discovered and has an ownable grid.

   ```text
   scrapyard-table|2
   now|100|8
   cluster|3|A/Farm|A/Barn|42|1|2|3|4|5|6|60|90|0|1
   grid|10|0|0|A/Barn|1
   ```

3. Keep the existing malformed-header and newer-version errors. Explicitly
   reject older positive versions on line 1, naming the supplied and
   supported versions. The current greater-than check alone would let v1
   through when it contains no live clusters. Require exactly 15 fields
   and use the existing strict `Flag` parser on field index 14. Reject an
   invalid value with its line number and a bounded message identifying
   `Discovered`. Never accept a missing field as false or a partial table.
4. Keep the existing `ClusterTracker.Load` and session failure path.
   **Opening a v1 development world loses active tracking of its clusters.**
   Their grids remain in the world. The loader logs the error, returns an
   empty table (clock 0, next id 1) and supplies the original text as
   `unread`. The director stays off for that session. It can start again
   after saving and reloading a readable table. On a successful save,
   `SaveData` writes the current v2 table and retains the old text in
   `Scrapyard.Table.Unread`.
   There is no automatic recovery from that copy. A world with no saved
   table still starts normally. Exercise rejection with synthetic text.
   Never use a player's save for this test.

### Checks and completion

- **Unit tests.** In `ClusterTableTests` verify fresh and repeated opens,
  a different id with the same plan, and a surviving cluster after a
  partial claim. In `TableTextTests` add the field to `AssertSame`.
  Round-trip a themed record saved during placement with a grid that
  survives `Loaded`. Check that `Placing` clears and `Discovered` survives.
  Keep the existing id, clock, grid and ended-entry assertions.
- **Field order.** Test the writer and reader independently. Write records
  with opposite values of `OnlyUnownable` and `Discovered` and compare
  their cluster lines to literals ending in `|1|0` and `|0|1`. Read both
  literals and assert each flag directly. Use no ownable grids in these
  tests and check the values before `Loaded`. An ownable grid forces
  `OnlyUnownable` to false in the saved-state constructor. A round trip
  alone would miss a swap made in both writer and reader.
- **Reader regressions.** Update valid headers and cluster rows throughout
  the tests, including malformed-input fixtures whose intended failure is
  elsewhere. Check the reason as well as the line where field count or
  version rejection could mask the intended error. Give the line 3 cases
  for `1,5`, `OnlyUnownable=2`, `Fa%rm`, `Barn%7`, the overflowing and
  space-prefixed ids, and ticks `101` and `-1` a valid final flag. Keep
  the duplicate-id and long-id rows at full width too. The old `|0|7`
  ending now tests an invalid discovery flag. Use 16 fields for the
  extra-field case and 14 for the missing flag.
  Test valid v1 text with and without live records, a future v3 header,
  and empty, non-binary, padded and very long flags.
  Verify a bad second record rejects the whole table. The long-field
  check must reach its intended parser. Retain the existing limitation
  that a cut exactly between complete lines can look like a shorter table.
- **Two Torch sessions.** Extend the existing cases without adding saves
  or changing their order. In `SaveReloadTest.cs`, check the completed
  Farm starts undiscovered. Set it true in the test before capturing
  `FarmTextNote`. After the restart, assert true directly on the live
  Farm as well as comparing its record lines. In `HalfClusterTest.cs`,
  check the in-progress record stays false before the save and after
  restart. Its hand-built plan has no theme. Keep the single save in
  the same update and retain all checks on placement and grid ownership.
  These checks prove persistence with a simulated discovery. A real
  player approach belongs to later tasks.
- **Unread text.** Extend `TableSavedSecondTest.Unreadable` with a v1
  table. Check for an empty table, one version error and the exact input
  returned as `unread`. Keep malformed flag checks in the unit tests.
  Leave the running world's table untouched. The actual write of the
  unread variable in a damaged world remains outside this run.
- **Finish.** Run the full suite and retain both starts and the result
  file as described under *How we work*. Update design §8 and §8a, the
  implementation notes and the roadmap's version and active-signal entries.
  Separate what the tests exercised from planned discovery and sync. Get
  Fable's result review and Hendrik's approval before committing code and
  documents separately.

## Task 4 — Server discovery and signal eligibility

**Decision.** The server records visits even when signals
are off. A later change of settings can reveal an unvisited cluster, but
can never bring back a discovered one. Use the existing `Discovered` flag,
`ClusterTable.Live` and the current theme registry. No second list of live
clusters, subscriptions to cluster events or changes to the save format.

**Scope.** Run discovery in the core now, including single player and the
player hosting a game. Provide a pure way to select the eligible signals.
Task 5 will turn that result into per-player sets and handle delivery.
Task 6 will connect delivery to the session and draw the markers. This task
adds no messages, commands, HUD code, configuration file or Workshop build.
The world switch stays off by default.

### Behaviour

- Check on the first server update and every 120 simulation ticks after
  that (2 seconds at normal speed). The interval is fixed in code, independent
  of the director, the saved clock and the marker's 15-second cycle. A visit
  counts at a sample. Passing through and leaving between samples can be
  missed. There is no extra scan on save or when a grid arrives.
- Check every connected human with a live character. A stationary player,
  a seated player, someone in a safe zone and someone in space all count.
  Use the character's location even when controlling something elsewhere.
  Ignore bots, logged-off bodies and absent, dead, closing or closed
  characters. A spectator camera, a remote grid or a remembered position
  cannot discover anything.
- A player discovers a cluster when the straight-line distance to its
  centre is at most `Radius + DiscoveryRange` (§5.2). Use all three axes
  and include equality. Default discovery range is 2,000 m. Ignore marker
  visibility, player movement, planets, terrain and line of sight.
- **Visit every kind of live cluster.** Include a disabled or missing
  theme, a standalone structure and a cluster still being placed. All
  follow one rule, and a theme that returns after a visit stays silent.
  Discovery is permanent for everyone while that record survives.
- **Wait until placement ends to offer a marker.** An arriving anchor
  already counts for a visit, but its job can still discard it. Once
  placement ends, use the tracker's decision about what remains live.
  A partial claim can leave another grid counting. A cluster made only
  of unownable grids still counts. Neither distance from the spawn site
  nor age can retire the record or its signal. A nearby admin spawn may
  be discovered before anyone sees a marker. A player approaching a
  director spawn can also cross the default 500 m margin before the
  first appearance.

### Implementation

1. **Discovery in `Engine/Signals`.** Give a small `SignalScan` the
   session's table, `SignalSettings` and a means of filling a reusable
   list of `Vector3D` positions. Use a simple countdown. On a due update,
   schedule the next scan before any external call. Skip player collection
   if the table has no live records. This shortcut applies only to
   discovery. Delivery must still be able to clear the last marker.
   Collect positions once, before changing any records, and clear the
   list even if collection throws. With no positions, do no distance
   work. Between scans do no enumeration or
   allocation. No world or theme switch may suppress discovery.

   Walk the live list by index on the update thread. Skip discovered
   records. For each remaining record compare `Vector3D.DistanceSquared`
   to the squared sum above. Stop at the first match for that record,
   set its flag and continue to the next record. Skip invalid coordinates
   and negative or non-finite radii. A negative or non-finite
   `DiscoveryRange` disables discovery for that scan. Reject a non-finite
   sum or squared limit before comparing distances. Do not call out to
   game code during the walk. No search of grids, identity history or
   spatial index.
2. **Eligibility in `Engine/Signals`.** Provide a separate operation that
   fills a caller-owned list on demand. Clear it first. Return immediately
   if world signals are off, before looking up themes. Walk the current
   live records, excluding discovered or still-placing records and invalid
   geometry. Skip null or empty theme keys and misses in
   `ContentRegistry.Themes`. Apply `SignalSettings.Allows` to the current
   definition. Return one value per eligible record in table order with
   its id, `Centre`, resolved label and packed RGB colour. No references
   to mutable records or theme definitions in the result.

   Finish discovery for **all** players before selecting anything for
   that scan. The result is a snapshot for the caller. Rebuild it on
   request so a record that ended, including at load, cannot linger.
   Do not build an unused snapshot in the session. Leave the 8 km display
   cutoff, network radius, empty replies and removal timing to later tasks.
3. **Game adapter.** Follow `GameDirectorWorld.Players` for the character
   check and `character.PositionComp.GetPosition()`. Share just that
   check and position read in a small helper. Extract them verbatim,
   leaving the director's filtering, player entries and planet and zone
   checks unchanged. Keep the finite-position filter in the signal
   adapter. Use the existing
   `MyAPIGateway.Players.GetPlayers` and `IsBot` pattern with a reusable
   list cleared in `finally`. Do not call
   `GameDirectorWorld.Players` from the scan. It also checks planets and
   safe zones, and the session can run without a director world.
4. **Session.** In `ScrapyardSession` create one scan with fresh settings
   on the server after tracking has loaded, independently of
   `StartDirector`. Keep it on the session instance. Run it immediately
   after the existing `UpdateEngine` call in `UpdateBeforeSimulation`,
   so tracking, placement and loot keep their order and budgets.
   Use the session's own `Guard` pattern for scan errors. On a failed
   player read, report the error and retry at the next interval with a
   fresh list. Log `signals: first discovery scan complete` once per
   server session after the first successful scan that queried the player
   list, even if it found zero players. Emit it from the session update so a
   test that calls the adapter directly cannot produce this evidence.
   A client joining a server never scans. Release the scan
   in `UnloadEngine` before tracking, including on a failed start. No
   static state, background work or added API handlers.

### Checks and completion

- **Timing and player input.** Unit test with a counting player source
  and an isolated table. Check updates 1, 120, 121 and 241, a fresh
  session, long empty stretches and a later arrival. A source that
  appends then throws must leave no discovery, stale position or retry
  on the next tick. Include an invalid position beside a valid one.
- **Geometry and ordering.** Use a centre different from `Site`, radius
  100 m and positions just outside, exactly at and just inside 2,100 m,
  including a vertical approach. Test a non-default discovery range.
  Negative, NaN and infinite ranges must leave discovery unchanged,
  even when the radius would make the sum positive. Cover overflow of
  the sum and square. A non-finite centre or a negative or non-finite
  radius must exclude the record from both discovery and selection
  without affecting a valid neighbour.
  Two players in either order must give the same result, including a
  distant observer listed before the visitor. One visit can discover
  several clusters. Leaving, advancing the clock or scanning again must
  never clear the flag. Keep a distant eligible record through a long
  interval to rule out expiry.
- **Switches and persistence.** With two live themed records, visit one
  with the world switch off. Round-trip through `TableText` and `Loaded`
  with surviving grids. Enable signals and check that only the unvisited
  record is offered. Repeat with the theme disabled and with a missing
  theme restored. Check a standalone record stays silent. Reuse an
  output list across calls, including a switch off. Check the id,
  centre, current label and colour, including a change of definition.
- **Lifecycle.** Use `Open`, `Add`, `Placed` and the real tracker table
  operations. Cover a visit during placement, a discarded anchor, an
  unvisited record becoming eligible at placement end, a partial claim,
  the last counting grid gone, an all-unownable cluster, a repeat spawn
  and a cluster that ends at load. No marker may survive in the next
  selection for a record that has gone.
- **Torch.** Extend `table-saved-first` in `SaveReloadTest.cs`, keeping
  its order and single world save. Exercise the real player adapter in
  the unattended world and verify it yields no positions. Replace the
  direct `farm.Discovered = true` with a call to the production proximity
  logic for that Farm using a synthetic position at its centre and the
  default disabled settings. Limit the synthetic visit to that record
  to avoid changing other cases' clusters. Assert the transition before
  `FarmTextNote`. Keep the second-session Farm and half-cluster assertions.
  The scan and this test can share the same per-record discovery method.
  Retain exactly one first-scan line per start in the Keen excerpts and
  check for scan errors. This proves the session ran the scan. The
  playerless run cannot exercise the shared helper with a live character.
  Record that gap in the notes and verify it in the player test.
- **Finish.** Run the full suite and retain the evidence under *How we
  work*. Update design §5.1, §8a and §10, notes and roadmap. Separate
  checks with supplied positions from observations with real players.
  Get Fable's result review and Hendrik's approval before the two commits.

## Task 5 — Server-to-client signal sync

**Approved 2026-12-14.** Hendrik agreed on registration in both
switch states, the retry schedule, a GUID per connection, the 4096-byte
budget, complete replacement of numbered sets and the 64-part limit
with explicit overflow reporting and recovery.

**Scope.** Build and test the protocol, the two ends of the exchange and
the player sample they use. Exercise them together through byte arrays
in tests. In Task 5, `ScrapyardSession` constructs the discovery scan
with the new roster source and no delivery component. It still runs
discovery alone. Task 6 connects the exchange to the live session,
registers the game handler and draws the result. Task 5 starts no
player server and publishes nothing. Leave `CommandWire` on 21337,
the probe on 21339 and the default switch off.
Use 21338 for signals. No new commands, save fields or settings file.

### Registration and trust

- **Task 5 interface.** Supply the sender, direction, received bytes and
  send operation to the protocol. Start the client clock at its first
  attempt. A send can deliver a reply synchronously before it returns.
- **Task 6 adapter.** Install the handler on the first update. Start
  ticking the client only after registration of the handler and, on a
  host, once the local human player exists. Never start a client on a
  dedicated server. Target each remote reply to its requester. A host
  feeds its own reply bytes directly to the local client.
- Generate one nonempty `Guid.NewGuid()` per client connection. Prepare all
  state before sending. Send the GUID only to the server, reuse it for
  retries and discard it at unload. Never log or save it. The server
  accepts only registration requests and takes the Steam id from the
  secure handler. Reject an empty GUID in every message. No player id,
  position or discovery comes from a registration packet.
- Immediately acknowledge every valid request with the world switch state,
  even without a character. With signals off, this is the only reply.
  Keep no registration, select no markers and send no sets, including
  empty sets. Keep discovery and checkpoint transfer unchanged. Treat the
  switch as fixed for this session. A reload registers anew.
- When enabled, install the registration before replying. Repeating the
  same GUID for the same sender only repeats the acknowledgement. A new
  GUID for that sender always starts pending. Discard all state for the
  old GUID, including whether the player was listed. Only a successful
  sample that sees the Steam id after registration marks it listed.
  Reject replies to a previous connection and late callbacks after unload.
- Attempt registration at offsets 0, 120, 360, 840 and 1800 simulation
  ticks (0, 2, 6, 14 and 30 seconds at normal speed). Count a failed send
  as an attempt. Stop on the first valid acknowledgement, complete set
  or unavailable reply. A fragment alone cannot stop retries. After
  five attempts keep listening for late replies. A silent connection can
  recover on reconnect. A disabled acknowledgement ends the exchange.
  A late acknowledgement cannot reset a set or an unavailable state.
- Check `fromServer` and the current GUID on **every** remote reply,
  including disabled acknowledgements, empty sets, overflow reports and
  each part. Forwarded broadcasts can have `fromServer` set. A matching
  GUID helps exclude stale traffic and guesses by other players.
  Anyone who can read the connection's messages or run code in either
  endpoint could copy it. See the
  [game and runtime checks](../Scrapyard-Implementation-Notes.md#phase-10-task-5--registration-and-delivery-checks).

Accept only these paths on the signal channel. The server must never
interpret a reply as a registration. A dedicated server has no local client.

| Receiver | Source | `fromServer` | Allowed kinds |
| --- | --- | --- | --- |
| Server | Remote player, nonzero sender | false | Registration |
| Host server | Its local human player, matching nonzero sender | true | Registration |
| Remote client | Secure handler with the current GUID | true | Acknowledgement, set part, unavailable |
| Host client | Direct local reply with the current GUID | No network callback | Acknowledgement, set part, unavailable |

### Sampling and sending

1. Keep the client, server and packet logic in `Engine/Signals`. Use a
   supplied send operation. In `GamePlayers` read connected humans once
   per sample, keeping Steam id and an optional finite live position.
   Reuse `TryPosition` and leave the director alone. Every live body can
   discover, including players who never register. A bot contributes
   neither a recipient nor a position. If human entries share a Steam
   id, use every live position for discovery but send one set to that
   id, using the first valid live position in roster order. With none,
   keep the id listed without a body.
2. Keep the existing scan cadence, updates 1, 121, 241 and so on. Let
   `SignalScan` use the same sample for discovery and delivery. Keep its
   empty-table shortcut when there are no enabled registrations. Any
   registration, pending or listed, requires a sample even on an empty
   table so joins, deaths, leaves and the last removal still work.
   Finish reading before changing any state. On failure clear scratch
   data, skip the sample and wait for the next due tick. Preserve the
   existing first-scan log and error guard.
3. Keep a registration while its player is listed without a character,
   however long spawning takes. A request can precede the first listing.
   Keep such requests pending and send no sets until listed. Allow up to 256
   pending Steam ids independently of listed players. At capacity log a
   rate-limited warning and evict the oldest unseen request for a new
   sender. An evicted client that already received its acknowledgement
   needs to reconnect. A repeat for the same id uses no extra slot.
   Once listed, drop the registration when a successful sample no longer
   lists the player. Release all state on unload.
4. Finish discovery for everyone before calling `Select` once for the
   sample. Skip selection if no registered player has a live position.
   For each live recipient keep eligible centres within twice the visible
   range (16 km by default), inclusive in 3D. Preserve table order and
   exclude nonfinite distances. The client will apply the visible range
   and HUD timing separately. A camera is never a condition for receipt.
5. Once the player has a live body, send the first set even if empty.
   Recompute every sample and send on changes to any marker or display
   setting. On the transition from a live body to none, send one empty
   set even if the previous set was empty. Keep the registration. On
   the first live sample after respawn send again even if unchanged.
   A death and respawn entirely between samples may go unseen. The
   display checks the live body each frame.

   For an unchanged live set or continuing overflow, refresh at the
   first successful sample at least 1800 ticks after the last batch
   sent, using a fresh sequence. If a batch send throws or the supplied send
   operation returns false, stop that batch and retry the current result
   on the next sample with a new sequence. Isolate recipients. The game's
   reliable send returns true even without proof of delivery. The periodic
   refresh covers undetected loss. Keep one batch per player per sample.
   Never send updates for individual cluster events or restart the
   client's HUD cycle.
6. Send parts of a batch together without the probe's artificial 60-tick
   pause. Plan the complete batch before sending. Hold no references to
   mutable records or the next sample's scratch lists. Keep sequence
   numbers increasing across refreshes, deaths and failed sends. A changed
   or empty set supersedes an unfinished older batch. Compare full values,
   including the exact centre, when suppressing unchanged sets.

### Binary messages

Use little-endian numeric fields and the byte order of `Guid.ToByteArray()`.
The 4096-byte budget covers the mod's entire byte array. Only loopback has
been measured. The director's spawn limit cannot bound a player's set,
especially with admin spawns.

| Fields in order | Bytes |
| --- | ---: |
| ASCII `SYSG`, version 1, kind, connection GUID | 4 + 1 + 1 + 16 = 22 |
| Registration (kind 1) ends after the prefix | 0 more |
| Acknowledgement (kind 2) adds enabled, exactly 0 or 1 | 1 more |
| Set (kind 3) adds positive Int64 sequence, UInt16 part index from zero, UInt16 part count, UInt32 total markers, UInt16 markers here | 18 more |
| Part zero adds visible range as a double, interval and visible duration as Int32 seconds | 16 more |
| Each marker has an Int64 id, three doubles for the centre, R, G, B, one byte of label length, then UTF-8 bytes | 8 + 24 + 3 + 1 + 1–64 = 37–100 |
| Unavailable (kind 4) adds a positive Int64 sequence to the prefix | 8 more |

The first part has 4040 bytes for records, enough for 40 maximum labels
or 93 `Salvage` markers. Later parts have 4056 bytes. Fill in order until
the next whole record would exceed the budget. A single empty part zero
with settings replaces a previous set with no markers. Never split a
label, truncate a set or pad the message.

- Reject wrong direction, channel, magic, version, kind or GUID, extra
  bytes, truncation, invalid counts, nonfinite centres and duplicate ids.
  Count rejected packets locally on each side without logging each one
  or keeping sender data. Keep the full signed id accepted by
  `TableText`. Require a positive finite range with a finite squared
  delivery radius and positive durations with visible time at most the
  interval. Avoid overflow converting seconds to ticks.
- Decode exactly the indicated 1–64 bytes with `new UTF8Encoding(false, true)`.
  Catch `DecoderFallbackException` and reject the packet. Share Task 2's
  label check and require its result to equal the decoded string ordinally.
  Reject leading or trailing whitespace on the wire. Leave XML trimming
  and inheritance unchanged.
- Apply the same validation before sending. Use strict UTF-8 for sizing
  and encoding too. If local data is invalid, including an unpaired
  surrogate that raises `EncoderFallbackException`, send no part of the
  batch. Log a rate-limited diagnostic on the server and retry the
  current result next sample. Keep the last complete set until a valid
  update arrives. Count invalid local data separately from overflow.
- Require 1–64 parts with index below the part count. Only a sole part
  zero with both marker counts zero can be empty. Otherwise each part
  carries at least one marker and at most 109. The declared total must
  accommodate all parts, agree across them and equal their sum at
  completion. Check each part's actual byte lengths before accepting it.
- Validate bounds before allocating or indexing. Track the highest
  sequence accepted for this connection, initially zero. A valid newer
  part or unavailable reply advances it and supersedes any pending
  assembly. A malformed packet cannot advance it. Ignore lower numbers
  even after a transfer fails or expires. Accept an equal number only
  for parts of the still-pending assembly.
- Keep one incomplete sequence and the last complete result. Accept
  parts in any order. Ignore identical duplicates. Discard the assembly
  on conflicting copies, inconsistent totals, duplicate ids or expiry
  600 ticks after its first part. Repeats never extend that deadline.
  Commit in part order only after all counts and ids agree. A newer
  complete empty set clears immediately.
- **Transfer limit agreed.** Allow up to 64 parts per player per set.
  The 256 KiB limit covers packet bytes only. The layout fits
  2560 maximum-size markers or 6015 with the default label. Even the
  shortest record needs 37 bytes. Bound counts by actual space and stop
  sizing as soon as the next record would require a 65th part.
- **Overflow.** Send none of the oversized set's parts. Log a rate-limited
  server warning and send a single sequenced unavailable reply (kind 4).
  Check sender, GUID and sequence just as for a set. A newer unavailable
  reply cancels older pending parts and hides stale markers immediately.
  Log the reason once per incident on the client. While oversized, check
  each sample and repeat the report at the normal refresh interval.
  Send the first set that fits on its next sample even if it matches the
  last set before overflow. Resume display only on a complete newer set.

### Checks and completion

- **Packets.** Test exact bytes independently of round trips, including
  GUID order, RGB, non-ASCII labels, a 64-byte label, exact 4096-byte
  fit and one byte over, 40/41 maximum labels and 93/94 default labels.
  Cover empty sets, invalid headers, all truncations, malformed fields,
  forged sizes, impossible counts, a zero-count part in a split set and
  the reassembly bound. Distinguish broken UTF-8 from a correctly encoded
  U+FFFD. Test untrimmed labels. Invalid input must neither throw nor
  change the last complete set. Check rejection counts without log spam.
  Give the encoder invalid display settings and an unpaired surrogate
  in the last part. Verify no partial send and recovery on correction.
- **Client and server together.** Route bytes in memory with two Steam
  ids. Exercise both switch states, a dropped request and reply, exact
  retry ticks and silence after the fifth send, a late answer, synchronous
  local delivery and a set or overflow report before acknowledgement.
  Check no send before the first client tick, a request on that tick
  and that an isolated part cannot stop retries.
  Verify disabled joins and reconnects stop after one successful exchange
  without retaining recipients or selecting markers. Check repeated
  registration, the accepted paths above, a zero remote sender, an empty
  GUID, wrong direction, forwarded messages with another GUID, reconnect,
  an old reply and teardown.
- **Delivery.** Drive the real scan with a supplied roster. Include a
  registration before listing, a listed player without a body for over
  a minute, failed reads, death, respawn elsewhere, disconnect and a
  reconnect between samples. Specifically, replace a listed sender's
  GUID before a scan sees the disconnect. A sample with that id absent
  must keep the new registration pending. Listing it later with a live
  body must deliver under the new GUID without another request. Test
  duplicate Steam ids, pending eviction, the exact 16 km
  boundary, a custom range, changes while stationary, removal of the
  last record, a visit by an unregistered player in either order and a
  failed send to one of two observers. Count queries and selections.
  With delivery absent, assert zero selections, no query on an empty
  table and unchanged discovery. With only a pending registration and
  an empty table, verify the player query and first empty delivery.
- **Send counts.** After a successful batch, expect no sends for 14
  unchanged samples and one fresh sequence on the 15th. Check both a
  live set and continued overflow. Start with an empty live set, lose
  the body, stay without one and respawn to an empty set. Expect one
  send on each transition and none while waiting.
- **Multipart.** Deliver out of order, omit parts, repeat or conflict,
  expire and supersede with a removal. Check exactly one replacement,
  no mixed generations, no stale revival and recovery on refresh.
  After applying 4 and expiring partial 6, reject complete 5 and the
  remaining parts of 6. Accept complete 7.
  Test 64 full parts and one record over capacity. The latter must send
  only the overflow report. Check both logs, suppression of stale markers,
  a delayed older report, recovery to the same set and recovery to empty.
  Record bytes, part count and ticks to application in the harness.
  Measure real delivery latency separately during the Task 6 player run.
- **Torch.** Exercise the production codec and both ends in a playerless
  case with supplied identities and a local byte transport. Include a
  GUID created inside the game, disabled registration, a split set,
  a malformed UTF-8 label and a clear. Check the real adapter's empty
  roster, one first-scan log
  line per start, and the existing Farm and restart checks. Register
  the case in both lists. This tests game compilation and local delivery
  logic. Live handlers, networking,
  real disconnects and rendering remain player checks for Tasks 6–7.
- **Finish.** Run the full suite and keep the evidence under *How we work*.
  Update design §8a and §10, notes and roadmap. Get Fable's independent
  result review and Hendrik's approval before separate code and document
  commits.

**Implementation checks, 2026-12-14.** The [Task 5 results](../Scrapyard-Implementation-Notes.md#phase-10-task-5--exchange-in-the-test-harness)
cover the packet format, both protocol ends, the roster change and the
playerless game case. The live core session still runs discovery alone.

## Task 6 — Session and display

**Execution authorized after review, 2026-12-14.** Hendrik asked to
review the plan and then execute it. The reviewed plan and registry
were committed in `21920ed` before the first upload or server start.
The [registry](../../tools/WorkshopTestItems.json) includes the allocated
ids from `7c9fc02`. Reuse the Unlisted probe and the separate test-only
core and example items. Hendrik approved the two staged baseline uploads
after plan review. Keep the approved baseline immutable.
Any different upload needs its own staged-content and target confirmation.

### Player checks before integration

1. **Probe.** Keep `SYSignals Local` and the loopback `SYSignals` server
   on `probe-02`. Compare the three scripts by hash across the checkout,
   staging, installed local mod and both Workshop downloads. Check current
   game builds in both logs and match the actual paths, world, session
   start, registration and unload. Follow the [hands-on recipe](#hands-on-recipe).
   The stock client is Hendrik's. Never run two Torch servers at once.
   Keep the password out of the repo, chat and evidence.
2. **Observations.** In each environment use `/syprobe show` while still.
   Aim at a distant fixed reference, turn off centre without translating
   and check alignment, then move toward the point and check the distance
   decreases. Check behind, screen edge, first and third person, cockpit,
   `SY Camera`, terminal, pause menu, no live body, then respawn. Note
   vanilla GPS visibility separately. Compare full, light and minimal HUD
   on the dedicated client too. Check 3440 × 1440 and a second viewport.
   Clear a visible marker while still and watch it disappear. Match
   observations to logs. A draw submission alone cannot prove visibility.
   Resolve discrepancies affecting the display rule before integrating.
3. **Stock-client baseline.** Use the [Workshop procedure](#workshop-access)
   for the tracked runtime files from `f934e90`, excluding `.gitkeep`.
   The core contains
   138 scripts, the placeholder definition and metadata. The example
   contains 15 definitions/prefabs, five XML files and metadata. Hash
   manifests live outside both packages in
   `SY-Phase10-Work/Task6/Baseline-f934e90`. Exclude caches, local metadata,
   the probe, test runner, add-on, tools, credentials and logs. Verify
   the two ids separately. Keep the core and example together in both
   mod lists, without the probe or local items. Leave the probe available
   for repeat tests.
4. **Separate planet save.** The probe platform is in space. The Farm
   needs atmosphere and the command rejects a site without a planet.
   Prepare a fresh creative EarthLike save on `SY-Torch-Player` from
   the stock PC `Earth Planet` template. Remove the template player and
   retain the station's shared medical room. Verify spawning. Keep the probe save
   unchanged. Back up the player config, retain loopback and password,
   match Hendrik's local test player to the active Steam account and
   assign Admin only in the disposable save's `PromotedUsers`. Verify
   access by command. Keep the account id out of the repo and evidence.
   Record world setting warnings, especially trash removal. No test host.
   Restore the original
   config after the run. Do not edit the suite world or personal saves.
5. Verify the baseline download, hashes and loaded mod paths on both
   sides. Check the registry summary, SCRAP faction and placeholders,
   then have Hendrik try `/sy director off` and `/sy theme Farm seed 1`
   on open ground. Distinguish an admin refusal, terrain rejection and
   missing content. Try another clear site on a placement refusal. Require
   the successful reply, cluster id, grid arrival and matching server log.
   Exclude clusters the director placed before being switched off.
   Check ordinary-player refusal only with a separate non-admin account.
   Record unavailable checks explicitly. Stop the player server before
   any automated run.

### Session integration

- Keep protocol and discovery in `Engine/Signals`. Put game calls in
  `Game`. Give the session one signal adapter, no state shared between
  sessions. Create the client only where a player can play. Once the
  server has a tracker, share one fresh `SignalSettings` between its
  `SignalServer` and `SignalScan`. Keep the shipping switch off. No
  config file, admin toggle, signal GPS entries or example content edits.
  A server that fails to start the engine must not handle requests as a
  client. Preserve admin commands and discovery independently of delivery.
- Put role routing and host readiness in one class used by the session
  and tests with supplied transport operations. Register the secure handler
  on 21338 on the first update, independently of 21337. Guard both calls
  and use an installed flag per channel. Retry only failed registrations.
  Start ticking the client once registered. On a host wait for a local
  human with a nonzero id. Tick the client before the early return for
  machines without a server scan. Keep the engine order and run the scan once
  after `UpdateEngine`. No second player query for delivery.
- Follow the [Task 5 paths](#registration-and-trust). Use reliable
  `SendMessageToServer` for requests and targeted `SendMessageTo` for
  remote replies. Feed local host replies directly through the client
  decoder. The host request can be synchronous. Route by machine role,
  sender and direction. Never broadcast or log GUIDs. Treat the game's
  `SteamUserId` as its service id. Keep the current set if it arrives
  before the camera. No client-side discovery.
- Guard registration, receive, update, draw and teardown separately.
  Extend the existing throttled error handling. Disable callbacks first
  on unload. Unregister only installed handlers, release both protocol
  ends and display before unloading tracking, including on partial start.
  A failed unsubscribe cannot keep an old session active or block the
  remaining cleanup. No callbacks retaining world state after teardown.
- Log enough once per session to verify handler registration, server and
  client roles and the switch acknowledgement. Keep ordinary changes and
  frames quiet. For player testing capture request, receipt, application
  and roster timing without identifying secrets. Check if a connected
  player ever leaves the roster during respawn. If so, resolve the lost
  registration before relying on the current disconnect rule.

### Display

- Use simulation updates as the clock. Start a single cycle for this
  client when the first nonempty complete set has a live local body and
  camera. Keep its origin across subsequent sets, clears, death, menus,
  HUD changes and overflow. A new session starts fresh. Use 64-bit ticks
  for seconds × 60. With defaults draw at offsets 0–179 of every 900
  ticks. No icon, label, distance or shadow during the other 720 ticks.
  Draw calls never advance time. A single-player pause freezes the cycle,
  even mid-appearance. Continue accepting updates while hidden.
- In the session's `Draw()`, skip dedicated, disabled, unloaded,
  unavailable, empty, missing camera, invalid or dead/closing body and
  HUD modes other than 1 and 2. Check the body each frame even if a clear
  was lost. Task 6 used the character for range. Task 7 changes the
  display to use the active camera for range, distance and projection.
  Keep spectator cameras
  without bodies silent.
- **Menus.** Hendrik confirmed the probe sat properly behind the terminal.
  Keep the same `BelowHud` layer for the terminal and pause menu, without
  an additional menu or cursor check. Do not expose signals through the
  GPS list or alter the player's HUD setting.
- **Edge indicators requested by Hendrik, 2026-12-14.** Keep eligible
  signals visible during the pulse even outside the camera view. Use
  the same inclusive visible range as dots (8000 m by default). Reject
  invalid positions, distances and viewports. For points in front use
  `WorldToScreen` once. Map normalized x and y to window pixels including
  the viewport offset and inverted y. For points beyond a side or corner,
  intersect the direction from the viewport centre with an inset boundary.
  At or behind the camera plane, use the camera's right and up components
  directly so the arrow cannot flip or divide by zero. Choose right for
  a point directly behind. Skip an undefined direction at the camera.
  Keep the arrow in theme colour with distance inside the viewport.
  Return to the dot when in view. No independent timer or GPS entry.
  The existing probe still clips off-screen points.
- **GPS-style labels requested by Hendrik.** Centre a 16 × 16 px
  `WhiteDot` on an in-view point. Show the name above it at scale
  0.7, fully opaque within 3% of viewport width from the crosshair,
  fading quadratically to zero at 15%. No name on an edge arrow.
  Centre distance below the dot, scaling from 0.7 near the crosshair
  to 0.5 away. Keep distance on screen beside edge arrows. Use metres
  below 1 km and kilometres thereafter, with at most one decimal
  for either unit. Omit trailing zeroes, for example `5 km`.
  Use the `White` font, theme RGB and a one-pixel black shadow. Check assets before
  drawing, retry missing assets and avoid partial output when unavailable.
  Keep asset and formatting caches session-owned and bounded by the current
  set. Avoid per-frame string creation for unchanged label and distance.
  No per-marker player or camera queries.

### Verification and completion

- Unit test first-set readiness, a late camera, 0/179/180/899/900,
  changed settings including large durations, no reset on refresh,
  empty and removed sets, respawn, disconnect, hidden discovery, overflow
  and recovery. Verify HUD modes, invalid inputs, inside/equal/outside
  range, different camera and body, all four edges, corners, points on
  and behind the camera plane, transitions between dot and arrow,
  nonzero offsets, two aspect ratios, name fade boundaries, compact
  units, text placement, rounding and RGB. Exercise both ends with
  supplied transport and real scan.
- Exercise role routing, delayed host readiness, immediate local reply,
  wrong channels/direction, no sends before registration, late callbacks,
  repeated teardown, partial registration failure and isolated faults.
  Test the shared client logic on a host and a remote peer. Check a set
  received before a camera and a removal during the hidden interval.
  Preserve all Task 5 tests.
- Run the full suite under [How we work](#how-we-work). Retain the report,
  output and current-run log excerpts from both starts. Verify server-only
  handler registration and no client display on each start. Keep the
  unattended suite playerless. Register `signal-session` in both first
  session lists. Send a valid registration via `SendMessageToServer`
  on 21338. Its synchronous dedicated sender is zero. Through the
  session's real handler assert exactly one additional rejection, no
  registrations, no replies and no client or display. On 21337 send
  `/sy help` with a ticket twice. In the offline suite sender zero has
  no admin rights. Expect one unticketed `AdminsOnly` refusal, then
  silence. Check before local suppression, since neither call produces
  a network reply to zero. Use read-only session diagnostics for the
  installed flags, role, rejection count and reply counts. Keep the
  existing commands case. Record supplied data checks separately.
- Measure sample and projection work, part counts and packet bytes with
  representative and crowded sets. Include continuing overflow. Distinguish
  local benchmarks from live latency and actual draw cost. Reuse the
  two test ids for the integrated builds after staged-file confirmation.
  Verify both ends run matching builds. Test disabled join and reconnect.
- **Test variants.** Generate a separate enabled staged core by replacing
  exactly `public bool Enabled;` with `public bool Enabled = true;` in
  `Engine/Signals/SignalSettings.cs`. For the glyph check only, insert
  `<Signal Label="Bergung ÄÖÜ – Épave" />` after the Farm anchor in
  staged `Scrapyard/Themes.xml`, UTF-8 without BOM and LF throughout.
  Keep the tracked example and defaults intact.
  Compare complete path and SHA-256 manifests against the integrated
  build and original example. Require only the named file to differ in
  each variant and verify the exact edit by reversing it byte for byte.
  Confirm the updated stages and restoration targets before submission.
  Leave the core test id on the integrated default-off build and the
  example id on the unchanged example. Record the manifest hash with
  each id, including uncommitted builds. Reverify ids, hashes and
  visibility. If review changes the build, verify a fresh staged upload
  before counting its player checks.
- **Single player and dedicated.** Use disposable local copies of the
  enabled core and glyph example on a separate local EarthLike save.
  Verify first local human readiness, synchronous registration, direct
  reply, one client, the first set and teardown on reload. On the stock
  dedicated client repeat with the matching enabled test items. Spawn a
  Farm at an explicit site within 8 km but outside discovery range.
  Check cycle timing and clearing, edge directions while turning,
  menu behaviour, off-centre projection, changing distance, non-ASCII
  glyphs and readability at both resolutions with Hendrik. Keep broad
  gameplay acceptance, persistence and phase closeout in Task 7.
- Update the design, notes, roadmap, handoff and persistent test ids.
  Record observed results separately from open player checks. Obtain a
  fresh independent result review, address findings, then get Hendrik's
  approval before separate code and documentation commits.

## Task 7 — Player acceptance and closeout

**Reviewed plan, 2026-12-14.** Hendrik authorized execution after
independent review, solo on loopback. No second player is available. Record
both live multiplayer gaps below. Keep the shipping switch off. This
task adds acceptance coverage. Change the core only for a demonstrated
defect, then repeat the affected tests with an identified build.

**Change requested during play, 2026-12-14.** The remote camera
showed the distance from the character left at the station. Hendrik
asked to use the active viewpoint for distance and the visibility limit
to support drone exploration. He made this decision after the plan
review and commit `f2280ff`. The Task 7 result review covered the change.
Apply this to dots and edge arrows for
markers already delivered. Preserve the character-based delivery limit,
discovery and live-body requirement. Test camera changes in one pulse,
the 8000 m boundary and the two ends of the exchange. Rebuild, repeat
the suite and stage both variants for confirmation. Use the saved
station and drone positions to compare Farms 2 and 4 before the seated
test. Restore the corrected default-off package after play.

### Preparation and evidence

1. Review the plan with Fable 5.2. Address findings and commit the
   approved plan on master before implementation or a server start.
   Follow [How we work](#how-we-work) and the
   [Workshop procedure](#workshop-access). No push. Keep the two Torch
   installations mutually exclusive. Use the stock client without a
   test plugin. Do not edit personal saves, the probe or the Task 6 worlds.
2. Keep scripts, manifests and evidence under
   `SY-Phase10-Work/Task7`, outside the checkout. Use a fresh copy of the
   unused starting state of `SYSignals Earth` on `SY-Torch-Player`.
   Confirm no existing Scrapyard table before copying. Give the copy a
   unique name, path and world id. Preserve EarthEasyStation, its shared
   medical room, creative mode, admin access for the test player, no
   trash removal, a password and 127.0.0.1:27017 only. Back up the current
   config, verify the instance, save, two mod lists and actual bound
   endpoint. Keep identifiers for accounts, credentials and private
   configuration out of the evidence. Never stop a connected player.
3. Set one-minute autosaves on the copy, including the dedicated settings.
   Record the effective interval and `PauseGameWhenEmpty`. Verify the
   save of record while the player is connected. Require a fresh readable
   checkpoint and sector, a successful snapshot completion in the log
   and the expected v2 table. Record file hashes. For a restart, have
   Hendrik disconnect, then stop the owned process between writes before
   the next autosave. Recheck hashes and immediately copy the verified
   world to a private snapshot outside the rotating backups. If another
   save intervenes, validate its completion and ledger again before use.
   Never depend on an autosave after disconnect. If autosave is ineffective,
   use a verified server save operation or resolve the setup first.
   Do not infer persistence from a disconnect or a line announcing a save.
   On each load check fresh logs for session, game versions, core and
   example paths, content summary, signal roles, errors and successful
   registration. Record the first set where applicable. Keep filtered
   logs, observations and table extracts separate. Extract only
   `Scrapyard.Table` from the private checkpoint and redact account ids
   in logs. The mod logs the first request and first set per session.
   Discovery and end need table comparisons and timed observations.
4. Reuse the [registered test items](../../tools/WorkshopTestItems.json)
   and the Task 6 manifests from `Integrated-20261214-100855`. Check the
   144 default core and 21 example files against the checkout and
   published downloads. The cache returned to default after Task 6. Retain the
   actual hash comparison on both machines or paths after each download,
   excluding generated caches. A stale copy invalidates that run.
   Keep the example on its original labels. Show Hendrik the staged
   contents and targets and obtain explicit confirmation before updating
   the Unlisted core test item 3856055120 and restoring it. The enabled
   variant must differ in exactly the one default in `SignalSettings.cs`.
   Verify that reversing it restores the original bytes. No new items.
   Never change the tracked default or introduce a settings command.

### Solo run on the dedicated server

- Keep a ledger by cluster id, theme, seed, site, actual centre, radius,
  discovery bit and surviving grids. Use `/sy clusters` for current
  distance and live status, the saved table for exact geometry and flags,
  and Hendrik's report for the HUD. Stop the director with
  `/sy director off` first on each server start. Account for automatic
  jobs already in flight. Exclude their markers from the comparison
  and change sites if ambiguous. Use `/sy theme Farm seed <n> at <x> <y> <z>`
  and wait for placement. Distinguish a failed spawn, a partial spawn
  with surviving grids and a successfully placed test cluster.
- **Default off.** Confirm the disabled acknowledgement and no signal
  through two expected intervals. Hold a stationary body at the station.
  Place one nearby Farm A within discovery reach, with ground clearance
  from the station, initially at `53365 -26725 12803` (about 900 m).
  Place distant B and C for the enabled run. Candidate
  sites from Task 6 are seed 1107080205 at
  `51671.0078125 -30014.6640625 11487.83203125` and seed 1563990494 at
  `54843.38671875 -24833.794921875 9261.8876953125`. Change a site on
  interference or unsuitable terrain. Verify B and C are each within
  8000 m of the observer, beyond 2000 m plus their own radius, and far
  enough apart to approach B without discovering C. Remain still for
  several 120-tick scans. Require A discovered, B and C undiscovered
  and all three live in a completed save. This tests visits with both
  switches off, including a stationary player.
- **Enable on reload.** Follow the connected save and snapshot steps above.
  Apply the confirmed core update and reload that save. Recheck both
  ends. Require an enabled acknowledgement and complete set. Near the
  station, distinguish B and C by direction and distance. A must remain
  absent while still live. Check the same records again after saving.
  An absence alone cannot distinguish a visit from a lost grid or range.
- **HUD and range.** Time two cycles at normal simulation speed, aiming
  for 3 seconds visible and 12 hidden. Record estimates separately from
  exact tick tests. Check a centred name, off-centre distance, turning
  through screen edges and changing distance with motion. Check full,
  light and minimal HUD, terminal and pause menu, first and third person,
  cockpit and camera, and another viewport where available. Dedicated
  play continues under menus. For single-player pause, verify both local
  mods against the enabled manifests and use a disposable copy if available.
  Reuse Task 6 glyph, registration and respawn evidence. Move the body
  straight up from the station without approaching B or C. Verify with
  `/sy clusters within 15000` that both centres are more than 8000 m
  away. Check the next pulse
  outside range, then both markers after returning. Allow for a sample
  and a full pulse interval. Camera motion alone cannot move the body.
- **Hidden discovery.** With the director still off, stage just outside
  B's measured reach (about 100 m outside), clear of C. Cross well inside
  during the hidden interval and remain for more than a scan. Note the
  pulse end, crossing and next pulse times and take the first completed
  save after the scan. Confirm B stays gone at the
  next pulse. Return to a point where both should be visible. Require
  C visible and B absent. Check the new save for B discovered, C
  undiscovered and both still live. Disconnect and reconnect without a
  restart, then separately restart on the verified save and join again.
  Repeat the comparison after each. Record the switch acknowledgement
  and any new director placement separately.
- **Special cases.** Use spare clusters after the persistence checks.
  Try an approach while seated, and a stationary visit inside a verified
  active safe zone with the cluster outside the zone but within reach.
  For remote control keep the character outside reach and move the
  controlled ship inside. Expect no visit until the character moves in.
  Check flags before and after each. For cluster end, spawn a separate
  themed Works cluster. Verify its marker and undiscovered state. Stay
  outside reach and use game admin tools only on uniquely identified
  counting grids of this disposable cluster. Check `/sy clusters` after
  each removal for a count change confined to that id. Require the
  marker gone, the id absent from live rows and a new `ended|` row
  matching its recorded centre and radius. Ended rows have no id.
  Skip an unsafe or unavailable setup and name the gap. Record what
  was actually tried, including skipped camera and resolution checks.
- **Cleanup even on a failed check.** Verify the save while connected,
  then disconnect and stop between writes as above. If saving fails,
  preserve available evidence and record the failure. Restore the approved default core
  if changed. Verify Unlisted status and downloaded hashes with a fresh
  server load on a separate clean copy. Restore the original server
  config byte for byte and leave both servers stopped. Report the client
  cache state separately. The user's local enabled test mods stay intact.

### Regression coverage and closeout

- Add a focused unit regression in `SignalDeliveryTests` using real
  table, scan, server and two protocol clients with supplied positions.
  Claim one of two counting grids while keeping a distant undiscovered
  marker. Claim or remove the last counting grid in separate cases
  and require the table end and removal on
  both clients at the next sample. Keep a second marker as a control.
  Verify no revival on refresh or fresh registration. Keep the existing
  hidden-interval, two-recipient discovery and reload tests. Review
  existing Torch save and cluster-end coverage separately.
- **Live gaps agreed with Hendrik.** No second account for a remote
  observer of shared discovery on a dedicated server, or for a remote
  client alongside the host on a player-hosted world. Carry both tests
  forward. In each, have one player visit and the other verify removal
  through the next pulse. Verify the host's own display separately.
  Simulated clients do not establish either live result. No live EOS
  result is claimed.
- Run the full suite on the dev instance, with no file edits during
  either start. Retain output, actual run id, report and both starts'
  timestamped log excerpts. Repeat after any code or test correction.
  Reconcile the results against the design and record passed, failed
  and unobserved checks in the notes. Update the roadmap and handoff.
  Obtain independent Task 7 result and whole-phase reviews from Fable
  5.2. Resolve findings with fresh re-checks as needed. Keep failures
  open until addressed. Obtain Hendrik's approval before separate local
  code/test and documentation commits. Leave Phase 11 for its own plan.
