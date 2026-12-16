# Phase 11 — Authoring tools and world settings

**Approved by Hendrik, 2026-12-14.** Phase 10 closed with
code `984da0a` and results `8bedc7c`. See the
[current handoff](2026-12-15-phase-11-handoff.md) for progress.
Fable 5.2 reviewed the first draft on 2026-12-14 and found
no blocker. Hendrik approved the revised plan, including documented
XML elements and portable settings, and asked to start Task 1.

## Outcomes

1. A server admin can inspect a setting, see where it came from, change
   it in chat and find that override in the world's XML file. Restarting
   the world preserves the change. Resetting it restores the built-in default.
2. An admin can switch signals off and back on while players stay
   connected. A visit made while signals are off still counts.
3. In creative mode an admin can request an authoring tool, equip it,
   select a hangar and then a vehicle without reopening chat,
   copy a valid pinned placement and reproduce the pose with
   the normal content loader and planner. The drawing identifies
   both pieces and their bounds.
4. An admin can diagnose a content error, inspect resolved values and
   enable detailed logging without filling every player's chat.
5. An author can export several children together, check terrain
   contact, copy a loot selector and see which blocks processing would
   remove or empty before committing those choices to content XML.

Read the [roadmap](2026-12-09-roadmap.md#phase-11-planning-inputs),
[design §9](../Scrapyard-Reimplementation-Design.md#9-configuration-and-admin),
[budgets](../Scrapyard-Reimplementation-Design.md#10-performance-budgets)
and [Phase 10 review](../Scrapyard-Implementation-Notes.md#phase-10-review).
Code paths below are relative to the
[core](../../mods/ScrapyardCore/Data/Scripts/Scrapyard).

## Decisions and recommendations

**Hendrik's decisions during planning**

- No live reload of the world settings file is needed. Read manual
  edits on world load. Admin chat changes must set and write the actual
  admin world settings directly. No separate save command.
- Only world settings can be edited. A key alone reads its value.
  Supply a value after the key to write it. Keep `reset` explicit for
  removing a world override. Theme and structure definitions stay in
  content XML. Admin inspection is read-only.
- Keep the world settings file portable. Use only `Version` on the
  root. Put each setting in its own element under a group, with
  documentation above it. A whole file can be copied to another save
  unchanged. Do not bind it to a world identifier.
- Changing the world signal switch in chat must affect connected
  players immediately, including those who joined while it was off.
- A child with any static grid requires `ground`. For a fully dynamic
  child, `/sy measure` chooses the placement from its support. Keep
  `ground` and `fixed` as manual overrides for dynamic children. If
  support is unclear, ask for a mode and leave the clipboard untouched.
- `/sy content` and `/sy errors` copy their reports to the requesting
  admin's clipboard. On join, notify admins only when errors exist
  and tell them how to request the reports. Never copy on join.
- In Task 6, keep `/sy director` to a short private summary for the
  requester. Move the full runtime report to a separate admin command,
  `/sy diagnostics`. Keep the temporary director switches unchanged.
- Use `SY` for chat. Suppress the local command echo and group related
  reply lines so the sender and optional timestamp appear only once
  per message.
- Provide one handheld authoring item with no crafting recipe. An
  admin command grants it. Switch between Measure, Loot, Ground and
  Processing, then select a mode within each tool. Remember the last
  tool and each tool's mode when switching or re-equipping.
- From Task 12, require Text HUD API (Workshop `758597413`) for
  Scrapyard Core. It is the only renderer for the persistent tool HUD.

**Proposed scope**

- Build settings first so admins can test signals with the shipping
  core. Follow with diagnostics and the placement tools. The two
  tracks meet in stock-client acceptance. Tasks 11–15 cover the
  additional authoring tools and the handheld item.
- Keep content loading at session start for this phase. Live content
  reload is a separate open choice in [design §12](../Scrapyard-Reimplementation-Design.md#12-left-to-the-builder).
  A registry replacement would need a policy for active director jobs,
  spawn callbacks, old prefab indices, queued loot and existing markers.
  Revisit it separately if requested. No file watcher or reload command.
- Keep the v2 cluster table and content schema version 1. No changes
  to discovery geometry, the 120-tick sampling interval, camera-based
  display, placement algorithms or random draws for unchanged settings.
  Keep Phase 11a investigations and Phase 12 content conversion separate.

## Phase at a glance

| Tasks | Deliverable | How to tell it works |
| --- | --- | --- |
| 1 | Verify game capabilities | Document the working storage, camera, drawing and clipboard paths. |
| 2–3 | World settings | Load a documented template and reuse a settings file unchanged in another save. |
| 3a | Compact chat | Keep replies private and group related lines under one short sender. |
| 3b | Command metadata | Generate `/sy help` for every existing command and verify the examples against the parser. |
| 4 | Chat editing | Save, reset and restart with the expected overrides. |
| 5 | Connected-player switch | Toggle signals without a reconnect, including a visit while off. |
| 5a | Content schema metadata | Cover every manifest and content XML element and attribute, including context-specific rules. |
| 5b | Valid content regression coverage | Compare the complete resolved values and their sources for both sets of valid XML examples. |
| 6 | Diagnostics | Check personal director status in chat, copy a runtime report and trace validation errors to their sources. |
| 7–10, including 8a and 9a | Authoring checkpoint | Reproduce the car in the hangar from chat and verify settings independently of the handheld item. |
| 10a | Wheel clearance investigation | Establish when a measured vehicle spawns above or inside a deck and recommend how to handle it. |
| 10b | Wheel roll and placement | Test whether a parked rover can be measured and saved at different wheel angles without shifting its placement. |
| 11 | Batch measurement | Copy ordered slots for one parent, marking references that need editing. |
| 12 | Handheld authoring tool | Grant and equip one item, measure and export, then re-equip with the last choices intact. |
| 13 | Ground contact | Compare terrain samples and preview a change to `GroundOffset`. |
| 14 | Loot rule authoring | Copy a block selector and see which blocks match each rule. |
| 15 | Prefab processing | See which blocks would be removed or emptied. |
| 16 | Acceptance and closeout | Reproduce an edited placement in the game and verify the default configuration. |

## Proposed admin interface

Extend the existing admin-only `/sy` parser and help. Preserve all six
current commands, including the session-only `/sy director on|off`.
The strings below are proposed syntax. Reuse quoted ids and qualified
`Mod/Id` references. Use invariant decimal points and explicit units.

**Compact chat for every command.** Keep `/sy` private. Omit the
input echo, including on syntax errors. Use `SY` as the sender.

- Give the outcome once. Prefer one short line. Skip headings on
  single-line replies, generic acknowledgements and repeated counts.
  Keep progress separate only when the player needs it before completion.
- For multiline output, use a short summary beside the sender and start
  each detail on a fresh line at the left margin. Avoid spacer rows.
- Give a specific error and the shortest useful remedy. Keep essential
  IDs, units, warnings and exact values. Put long reports on the
  clipboard only when requested. Keep full diagnostics in the log.
- Use one place for each confirmation. Do not echo HUD feedback in
  chat. Preserve the command syntax, log identifiers and clipboard data.

Leave timestamps to the player's [chat preference](../Scrapyard-Implementation-Notes.md#admin-commands-design-9).

**Transient confirmations (proposed).** Follow the
[MES notification example](2026-12-14-phase-11-task-3a-compact-chat.md#transient-feedback)
for a clipboard handoff in Task 6. Show a brief local HUD notification
once. Keep durable results, errors, warnings and refusals in private
chat. A minimal HUD can hide notifications. Tool and mode changes
update the [equipped tool panel](#task-12--equip-the-sy-authoring-tool)
in place.

| Command | Effect |
| --- | --- |
| `/sy settings [group]` | From Task 6, copy the complete settings list or one group, including values, sources, units and timing. |
| `/sy settings Director.SpawnChancePerTrigger` | Show effective value, source, any saved override and next-load value if different. |
| `/sy settings Director.SpawnChancePerTrigger 0.4` | Validate and persist one world override. Report old value, new value and application time. |
| `/sy settings Signals.Enabled` | Show the current switch state without changing it. |
| `/sy settings Signals.Enabled true` | Persist and switch connected players on. The default remains off. |
| `/sy settings reset Signals.Enabled` | Remove the world override. The world switch falls back to off and applies immediately. |
| `/sy show theme ScrapyardExample/Farm` | Copy the theme with its anchor, slots, inherited signal label and colour. |
| `/sy show structure "(NPC-SY) Hangar #01"` | Copy resolved values, sources, profile overrides and slots. Pools and individual slots also support inspection. |
| `/sy director` | Show the director state, active job count and your own status in private chat. |
| `/sy director on`, `/sy director off` | Switch temporarily and confirm the state in one line. |
| `/sy diagnostics` or `/sy diag` | Copy the full runtime report to the requesting admin's clipboard. |
| `/sy content` | Copy the loaded mods, content IDs and counts per definition to the admin's clipboard. |
| `/sy errors` | Copy validation errors and warnings, with their sources, to the admin's clipboard. |
| `/sy debug on`, `/sy debug off` | Convenience forms of the persistent logging setting. |
| `/sy tool` | Give the requesting admin one non-craftable SY Authoring Tool to equip from their toolbar. |
| `/sy measure from [as <structure>]` | Select or replace the parent under the crosshair. |
| `/sy measure [as <structure>]` | Check for static grids, then support if needed. Explain the mode, show the measurement and copy a pin only for an exportable pair. |
| `/sy measure ground [as <structure>]` | Force terrain-relative placement with horizontal offset and yaw. |
| `/sy measure fixed [as <structure>]` | Force a fully dynamic child's exact position and orientation relative to the selected parent. |
| `/sy measure add [ground\|fixed] [as <structure>]` | Append a child to the current parent's batch without copying. |
| `/sy measure undo` | Remove the last child from the batch. |
| `/sy measure export` | Copy sibling `<Slot>` elements and report how many references need editing. |
| `/sy measure clear` | Clear the parent, batch and drawing. |
| `/sy ground [metres]` | Preview terrain contact for the aimed piece with its effective or a trial ground offset. |
| `/sy ground copy` | Copy the previewed `GroundOffset` attribute. |
| `/sy loot inspect` | Copy the aimed block's loot selector. |
| `/sy loot preview [<rules>]` | Highlight matching and unmatched inventory blocks on the aimed piece. |
| `/sy processing [<rules>]` | Highlight blocks that the processing rules would remove or empty. |

If either selection is an independent group inside a tracked prefab,
all measurement modes give values only. Keep the clipboard and any
existing batch intact. Reject `as` on the group. A vehicle spawned by
a separate slot remains a separate structure.

For a setting that changes on next load, an example response is
`Director.SpawnChancePerTrigger saved as 0.4. Active 0.6 until next world load.`
A reset affects one field. An effective value equal to an explicit
override stays explicit until reset. Reject unknown keys, ambiguous ids,
malformed or overlong values and extra arguments without changing
anything. Each private chat message has a 1983-byte UTF-8 body budget
including line breaks. Clipboard reports use a separate delivery path.

## Reusable documentation metadata

When defining metadata, keep the facts separate from XML comments,
short chat messages and wiki formatting. Phase 13 owns the wiki generator.
Apply this principle as each feature changes.

- **Settings.** Generate the template comments and examples from the
  same catalogue used for validation and settings help.
- **Commands.** Keep syntax, argument types, optional and mutually
  exclusive forms, permissions, effects and examples with the command
  definitions. Use them for help and test examples against the parser.
- **Content XML.** Build on the XML classes, `KnownNames` and their
  consistency tests. Describe valid parents, attributes, children,
  cardinality, value constraints, defaults and inheritance where they
  are defined. Reuse those facts for diagnostics and reference examples.

Task 2 covers world settings. [Task 3b](#task-3b--command-metadata)
and [Task 5a](#task-5a--content-schema-metadata) cover all existing
syntax. From then on, update the metadata and examples in the same
change as each new or revised command or XML field. Keep the coverage
tests in the normal unit suite.

## Settings contract

Use `ScrapyardSettings.xml` in server world storage. The root has
only the schema `Version` attribute. A chat key such as
`Signals.VisibleRange` maps to the `VisibleRange` child of `Signals`.
Each scalar value goes in the element text. This convention applies
to the admin file only. Keep the existing content XML conventions.

Generate all groups on first use. Put each setting's documentation
in a separate comment immediately above its commented-out example.
The fresh template has zero active overrides. Missing and commented
settings use the built-in default. An active element is explicit even when its value
equals the built-in default. This excerpt shows two active overrides
after an admin has edited the file.

```xml
<ScrapyardSettings Version="1">
  <Director>
    <!-- Chance of a spawn attempt after the travel trigger.
         Default 0.6. Range 0 to 1 inclusive. Applies on next world load. -->
    <SpawnChancePerTrigger>0.4</SpawnChancePerTrigger>
  </Director>

  <Signals>
    <!-- Show periodic HUD markers for undiscovered sites.
         Default false. Accepts true or false. Chat changes apply immediately. -->
    <Enabled>true</Enabled>

    <!-- Maximum distance from the active camera in metres.
         Default 8000. Must be positive. Chat changes apply on the next scan. -->
    <!-- <VisibleRange>8000</VisibleRange> -->
  </Signals>
</ScrapyardSettings>
```

- A single list of supported fields drives parsing, startup validation,
  formatting, template generation, command help and source reporting.
  Generate each description, built-in default, units where applicable,
  allowed range or choices and chat application time from that list.
  State in the file header that manual edits apply on world load.
  Use explicit C# 6 accessors. Keep typed settings per session.
- **Hendrik's Task 2 decision.** All global settings are admin-only.
  Use the explicit world value or its built-in default. Content mods
  have no role in this choice. A reset always returns to the built-in
  default, regardless of which mods are loaded.
- Accept only world keys in chat and in the world file. Reject theme
  and structure entries with a clear diagnostic. Theme weights,
  signal labels, colours, per-theme signal flags and structure fields
  follow existing content inheritance. Never write content definitions
  or copy resolved content values into the world file.
- Parse strings before conversion. Reject non-finite numbers, overflow,
  wrong types, duplicates, unknown fields and invalid combinations
  with file, field, bad value and remedy. Keep independent valid fields
  on load. Fall back as a group for invalid coupled fields, with a
  warning naming the chosen values. A malformed or newer file stays
  untouched. Use safe defaults with a clear diagnostic and block writes
  until the file can be read safely.

### When changes take effect

Every successful chat edit writes the world override before reporting
success. No reload is needed for a live field. For a startup field, the
reply explicitly says `saved for next world load` and shows the active
value as well. Task 4 implements this split for the 30 editable keys.

| Group | Application point |
| --- | --- |
| `Signals.Enabled` | Immediately after a successful write. See Task 5. |
| World signal ranges and timings | Next scheduled scan. Recompute affected sets and preserve the pulse origin for ordinary changes. A discovery-range increase can permanently discover sites. |
| `Director.Enabled` | Persist the startup state and switch immediately when available. If the director failed to start, save or reset for the next world load and report that it is unavailable this session. An unreadable table still prevents startup. |
| Director tuning | Next world load initially. Some checks and jobs capture values at construction. |
| Spawn budgets, piece timeout, burial, tracking and loot | Next world load initially. Never change the rules midway through a job, split or pending loot fill. |
| Debug logging | Immediately after a successful write in Task 6. |

When a write or reset increases discovery range, warn in the reply
that newly discovered sites will stay discovered if the range is
lowered. Include this warning in the setting's help and XML comments.
Test a scan after an increase and after reversing it.

`/sy settings Director.Enabled` shows the running value first, with
the saved source and any difference. Identify a temporary
`/sy director off` or `on` and any startup failure separately. A saved
edit or reset of this key supersedes the temporary choice even when
the saved value was already the same. Unrelated edits leave it alone.
If the director is unavailable, a settings edit never tries to start
it. The temporary switches still require a running director.

## Work in reviewable tasks

### Task 1 — Prove game integration points

**Completed and approved on 2026-12-14.** Code and tests are in `ff57255`.
Fable 5.2 reviewed the [probe results](../Scrapyard-Implementation-Notes.md#phase-11-task-1-probe)
and found no blocker. Tasks 8 and 9 cover the remaining targeting and
support checks. Task 12 covers the live binding hint and permissions.

Before relying on a new API, check the installed binaries and whitelist.
Separate existing findings from the probes still needed. Use a disposable
test world and a stock client for visual and clipboard checks. No change
to the release package is needed to choose the approach.

- Verify world storage access early enough for content validation,
  comment-preserving XML edits, backup and recovery after a failed
  write, and the different script assembly folders. Compare actual
  local and Workshop core paths, including two saves sharing a session
  name, rename, Save As and a backup restore. A writer
  truncates on open. See [persistence](../Scrapyard-Implementation-Notes.md#persistence-design-54-8).
- Check camera rays from first person, third person, cockpit, remote
  camera and spectator. Verify mechanical grouping, live grid and block
  geometry, the clipboard on the requesting client, and client-only
  drawing of axes and boxes. Check whether a distant server can resolve
  the hit and what happens outside client replication range.
- Verify selection of an individual block on a subgrid, reading the
  identifiers and names needed for rule matching, and drawing bounded
  sets of block highlights and terrain points on a stock client.
- In a disposable test mod, prove that a distinct inert hand item can
  be granted, placed on the toolbar, equipped, recognised and put away
  on a host and a stock dedicated client. Verify no recipe is generated.
  Check click handling, held buttons, UI focus, inventory
  replication and what the server can verify about the equipped item.
  Try the game's Reload action with default, remapped and unassigned
  bindings. Check for input conflicts and verify the displayed hint.
  Check whether creative players can find and equip it without the
  grant, including a non-admin. Check toolbar visibility and unintended
  built-in actions or effects for each input in creative and survival.
  Record any limitation before choosing the item definitions for Task 12.
- Test short downward rays from multiple points under a resting piece.
  Verify that the server can skip hits on all of the child's own grids
  and distinguish supporting grids from terrain. Use real wheels,
  slopes and a thin floor above terrain to establish a bounded sample
  count, contact tolerance and minimum evidence for a reliable choice.
- Verify a reliable targeted switch notification, reply and local-host
  callback path. Establish a usable player lifecycle hook or a bounded
  retry strategy that tolerates a temporary gap in the player list.
- Check delivery of a multi-message report to a stock client, writing
  it to that client's clipboard and pasting the exact result. Determine
  which failures, if any, the mod can detect. Verify
  a joining admin can receive a notice with signals disabled.
- Record usable calls, failed alternatives and actual observations.
  Resolve any missing capability before its dependent task. Pin down
  the file update strategy, message formats, limits and measurement
  tolerances in the detailed task plans.

### Task 2 — Define settings, validation and value sources

**Completed and approved on 2026-12-14.** Code and tests are in `89637bc`.
See the [detailed Task 2 plan](2026-12-14-phase-11-task-2-settings.md)
and [verification notes](../Scrapyard-Implementation-Notes.md#phase-11-task-2-settings-and-value-sources).

Keep this task pure. Inventory every consumer before introducing a key.
Cover all 18 director fields, the startup switch, spawn budgets and
timeout, tracking memory and split frames, loot budget, static burial,
the five world signal fields and debug logging.
Keep `GroundSamples.MostForOnePiece` at 100000 as a fixed protection
against oversized footprints unless a measured need justifies a change.

- Use existing constants and typed defaults as the baseline. Preserve
  valid zero meanings such as `ContainersPerTick=0`. Validate positive
  run intervals, candidate and work budgets, finite distances, chance
  in [0,1], ordered spawn bounds, nonnegative counts, positive travel
  trigger and safe tick conversions. Retain the area and heading-life
  warnings with actual values. Validate visible durations and ranges
  against the signal encoder. Preserve the existing theme validators.
- Remove the `SettingsXml` placeholder and `NotYet` flag. Report a
  manifest `Settings` block as unsupported and keep valid sibling
  content. Test invalid fields, content inheritance, extension and
  replacement order, duplicate ids, unknown names and explicit reset
  to the built-in world default.
- Test the admin template separately. Require one documented example
  per key. Activate each example and parse it with the world reader.
  Reject duplicate active elements and settings written as attributes.
  Verify that comments never supply a value and that the excerpt above
  activates only `Director.SpawnChancePerTrigger` and `Signals.Enabled`.
- Capture value origins when resolving definitions, including profile,
  mod defaults and extensions. Do not infer the source later by
  comparing values that happen to be equal.

**Done when** empty settings reproduce today's values, the generated
template parses to zero overrides, and tables of valid and invalid
inputs give deterministic values, origins and diagnostics.

### Task 3 — Store and wire world settings

**Completed and approved on 2026-12-14.** The plan is in `83db208`
and the code and tests are in `24dba31`.
See [verification notes](../Scrapyard-Implementation-Notes.md#phase-11-task-3-world-storage)
and the [detailed Task 3 plan](2026-12-14-phase-11-task-3-world-storage.md)
for file handling, startup order, service wiring and verification.

Read on the server in time for `ContentLoader.Load` and
`ContentValidator.Run`. Resolve admin settings before validation
that depends on them. Apply owner checks after factions
exist. Pass the same resolved values to the session's consumers.

- Replace hard-coded reads in the director and clearance checks,
  `SpawnRunner`, `SpawnJob`, tracking, loot and signals as needed.
  Keep the director and manual planning within one shared sample
  budget. Keep both uses of the split window and both uses of static
  burial in agreement. Verify no-setting runs against the existing
  recorded plans, random draws, table format and budget tests.
- Generate the template only when absent. Never overwrite an unreadable
  file. Keep settings out of `Scrapyard.Table`. Use a separate test
  storage location and check a second launch with a non-default value.
  Verify reads of UTF-8 files with and without a byte order mark.
  Pass text without a leading U+FEFF to the Task 2 reader. Preserve
  the original encoding information for subsequent edits.
  Confirm the stored file is in the session-name folder and document
  what Save As and backups omit.
- **Portability.** Copy the entire XML file into another save's core
  storage folder before loading it. Apply the same version and value
  validation as for a local file. Verify that explicit values travel
  unchanged and omitted fields use built-in defaults, even with a
  different mod list. No identity check or extra world variable is needed.
- **Shared storage.** Saves using the same storage root, session-name
  folder and script assembly share a settings file. Document distinct
  session names for independently configured saves. Test that case
  and a shared path. Back up the XML separately and copy it to the
  destination storage folder after a rename or Save As if needed.

**Done when** a real two-start run proves that explicit overrides and
built-in defaults work in the services that consume them, and ordinary worlds
without overrides behave as before.

### Task 3a — Compact chat for existing and new commands

See the [detailed Task 3a plan](2026-12-14-phase-11-task-3a-compact-chat.md)
for message boundaries, routing, tests and stock-client checks.
The [implementation notes](../Scrapyard-Implementation-Notes.md#phase-11-task-3a-compact-chat)
record the results and current Workshop build.

**Compact replies for all commands.** In `CommandChat.Entered`, keep
`sendToOthers = false` and remove the local echo. Leave ordinary chat
alone. Send related lines together for help, cluster lists, director
status and new commands. Group each answer on the server before local
display or targeted delivery. Send spawn progress immediately, then
one concise completion. Include details only for omissions or failures.
Never combine unrelated commands,
recipients or replies that arrive at different times.

Use the first row of a multiline reply for a short heading, such as
`Commands`, or a useful summary, such as the director state. Give
details the full chat width. Keep individual answers, errors and
refusals concise and free of added headings. Join lines with `\n`.
Start another message before the next whole line would exceed
`CommandWire.MostLineBytes`, counting headings and separators. Only fit
an individually oversized line with the existing UTF-8 ellipsis rule.
Keep the ticket checks and the exact single-message refusal unchanged.
Show the refusal once per sender per server session. Later denied
requests stay silent. Check permissions on every request so a newly
promoted admin can use commands immediately.
Test exact fit, a separator crossing the limit, multibyte characters,
line order and delayed completion. On a host and a remote client, check
that a valid or malformed command has no echo, ordinary chat still works
and each multiline message shows one `SY` and at most one timestamp.
Try both timestamp settings. Never change player preferences in the mod.

### Task 3b — Command metadata

See the [detailed Task 3b plan](2026-12-14-phase-11-task-3b-command-metadata.md)
for command forms, generated output, parser compatibility and tests.
The [verification notes](../Scrapyard-Implementation-Notes.md#phase-11-task-3b-command-metadata)
record the generated help and parser comparison.

Replace the hand-written help in `Engine/Commands/AdminCommand.cs`
with help rendered from the command definitions. Cover `help`, `theme`,
`structure`, `clusters`, `repeat` and `director`, including bare `/sy`
and every supported form. Keep existing syntax and behaviour.
Task 6 will update the director description and register
`/sy diagnostics` when clipboard delivery is available.

- Record each command's purpose, permissions, effects, argument names
  and types, defaults, optional arguments, alternatives and examples.
  Share rules for quoted and qualified ids, seeds, coordinates and GPS
  input. Distinguish the temporary director switch from a saved change.
- Use the same command names and forms for parser lookup and help.
  Keep server-side permission checks in place. Generate concise private
  `/sy help` output with `Commands (/sy [help])` as the heading and
  Task 3a's grouping and byte limits.
  Keep fuller descriptions and examples available separately for Phase 13.
- Test coverage in both directions. Fail on any command or supported
  form missing metadata, a duplicate entry or a documented form the
  parser cannot reach. Parse examples without executing commands and
  assert the resulting command and arguments. Cover conflicting options
  and confirm every form appears in help without truncation.

**Done when** all six commands have tested help and examples. Adding
a command without metadata fails the suite. Task 4 registers the new
settings commands here and uses Task 2's catalogue for key-specific help.

### Task 4 — Edit admin world settings from chat

See the [detailed Task 4 plan](2026-12-14-phase-11-task-4-chat-settings.md)
for command syntax, application timing, XML preservation, backup,
interrupted writes and the two-start test.
The [Task 4 results](../Scrapyard-Implementation-Notes.md#phase-11-task-4-chat-settings)
cover all 32 keys, including the two switches that still require XML edits.
The session uses a separate active copy. Task 5 must keep this separation
when it enables chat writes for `Signals.Enabled`.

Extend the existing server-authorized command path. Use the same
field definitions and validators for chat and XML. Serialize edits on
the game thread. Maintain the active configuration and any values
pending the next world load separately.

**Hendrik's decision.** Any error in the loaded settings XML blocks
all chat settings writes and resets until the admin corrects the file
and reloads the world. This includes unknown keys and invalid pairs
even when the reader falls back to defaults. Reads remain available.
Ordinary tuning warnings alone allow edits. Test that refusals leave
the file, backup and running state unchanged.

1. Check admin rights, then resolve the world key. Task 4 lists
   settings by page until Task 6 replaces paging with clipboard
   reports for the full list and individual groups. A full key with no value
   reads the setting without writing the file or notifying clients.
   One value after a key requests a write, including `0`, `false` or
   a quoted string. Only `reset` before the key removes an override.
   For writes and resets, build a candidate from the explicit overrides
   and validate the field and its dependencies against both active
   and next-load values where relevant.
2. Check that the file still matches the last successful read or write.
   Refuse a conflicting write, including a live switch change. Say
   `Settings file changed. Reload the world to adopt it or restore the
   previous file and retry.` Reads continue to show active values.
   Do not discard external edits. Test recovery by both routes.
3. Edit only the target element. Update an active value in place or
   replace its generated commented example with the active element.
   If missing, insert the documented setting and its group as needed.
   Reset restores the commented default and resumes the built-in value.
   When a single matching example already exists, keep it and remove
   only the active element. Reset of an omitted field leaves the file unchanged.
   Preserve documentation, manual comments, formatting outside the
   edit and unrelated overrides. Keep a verified last-good
   copy before opening the original for writing. Write, close, read back
   and verify. On failure keep the active state unchanged, recover the
   last-good file where possible and report any recovery failure.
   At startup automatically restore only a confirmed partial write.
   Both the backup and pending XML must validate. The main file must
   be present, incomplete and an exact byte prefix of either one.
   Use the [same completeness check](2026-12-14-phase-11-task-4-chat-settings.md#one-completeness-check-for-both-tables)
   during an edit and on restart. A complete main file always wins.
   Preserve ambiguous damage for
   manual recovery. Test interruptions as well as thrown exceptions.
   The mod cannot rely on an XML DOM. Use a focused text editor for
   the supported schema and validate the resulting XML before writing.
   See `UnknownNameScan` for the whitelist constraint. Test comments
   containing fake tags, escaped text, empty groups, repeated writes,
   missing groups and reset of the final override. Verify that a write
   followed by reset on a fresh template restores the original text.
   Refuse an ambiguous edit without touching the file.
4. Apply live changes at a safe update boundary. Reply privately with
   the value, source and application time. If an operation cannot be
   activated, expose that failure and reconcile the saved and running
   values. Never report a live success for an unapplied edit.

Test reads, writes and resets of world keys. Distinguish a numeric
value from a list page. Reject theme and structure edits, empty values,
extra arguments and values after a reset. Verify that reads and
rejected edits have no side effects.
Test malformed chat, non-admin requests, repeated edits, two admins,
file conflicts, write and verification failures, reset, restart and
command length limits. Keep edits that require a later task disabled
until the corresponding runtime behaviour exists. Task 5 delivers the
live signal switch.

**Done when** a command can change and then reset an override in the
same XML file an admin edits by hand. Restart tests must demonstrate
both persistence and the return to built-in defaults.

### Task 5 — Switch signals during play

See the [detailed Task 5 plan](2026-12-14-phase-11-task-5-live-signals.md)
for the v2 message layout, registration and recovery, switch timing,
idle measurements and stock-client checks. See the
[Task 5 results](../Scrapyard-Implementation-Notes.md#phase-11-task-5-live-signals)
for verification and coverage gaps.

Phase 10 acknowledges disabled registration and forgets the caller.
A client that received `enabled=false` stops retrying and rejects marker
sets. Changing `SignalSettings.Enabled` alone cannot fulfil the new rule.

**Hendrik's decision.** Renew registration every 1800 simulation ticks
(30 seconds at 60 ticks/s), even while signals are off. A normal renewal
exchanges 83 payload bytes per remote player and carries no markers.
Keep a bounded record of the recipient and connection GUID separate
from active delivery state. While off, skip marker selection, set
construction, empty sets and periodic marker refreshes. Continue shared
discovery, including with the director off.

- Notify every registered client of a committed switch change on the
  same update, independent of the next discovery sample. Deliver the
  host's reply directly. Bind switch changes to the connection GUID
  and an increasing revision.
  A newer switch invalidates all older acknowledgements, partial sets
  and packets. Require the current GUID and correct direction for every
  reply. A switch acknowledgement confirms the switch state only,
  never a marker set. Version the wire change and specify mixed-version
  behaviour before coding it. Preserve the 4096-byte and 64-part limits.
- On disable, stop sending sets, cancel obsolete batches and immediately
  hide and discard markers on receipt, even mid-pulse. On enable, start
  a fresh delivery for each connected player without a reconnect.
  A live body gets an initial complete set, even if empty, by the next
  successful scan. A waiting player gets one after spawning. Start a
  fresh pulse with the first drawable nonempty set after re-enabling.
- Confirm receipt of switch changes and retry missing confirmations
  without sending marker data while disabled. Bound pending records and
  retry frequency. Handle same-id reconnects, duplicate requests, stale
  callbacks and disconnects. Do not lose future updates after one
  transient player-list omission. Test recovery after several applied
  sets. If registration restarts at sequence one, distinguish it from
  stale packets without accepting any older set. Keep disabled bookkeeping independent
  of the empty-table discovery shortcut. Measure the idle cost.
- Test off-join → on → off → on with no reconnect, enabling while dead,
  simultaneous joins, dropped or reordered control packets, old parts
  arriving after a toggle, rapid edits, reconnect during a multipart
  send, host reentrancy and two simulated remote clients. Verify that
  resetting the override to off and a failed settings write both behave
  correctly. Keep the Phase 10 range and camera regressions.

**Done when** a stock client joins a default-off server, sees a signal
after the chat switch, sees it clear on disable, visits another site
while off and sees only surviving unvisited sites on re-enable. Repeat
on a local host. The next world load uses the saved switch with an
unchanged production core.

### Task 5a — Content schema metadata

See the [detailed plan](2026-12-15-phase-11-task-5a-content-schema.md)
for context-specific rules, examples and compatibility checks. At
Hendrik's request, generate an editor XSD from the same metadata and
include it with the core and example as described in design §4.2.
The [validation amendment](2026-12-15-phase-11-task-5a-content-schema.md#4-amendment--share-validation-with-the-live-loader)
derives the scanner's index from the catalogue and uses common rules
for input values and defaults. The [second amendment](2026-12-15-phase-11-task-5a-content-schema.md#5-second-amendment--field-definitions-drive-routine-reads-and-diagnostics)
binds routine parsing, defaults and diagnostics to the same fields
used by the editor. Keep the existing validators for resolved
combinations and references.
See the [editor guide](../Content-XML.md) and
[verification results](../Scrapyard-Implementation-Notes.md#phase-11-task-5a-content-schema).

Cover the full existing version 1 `ScrapyardManifest` and
`ScrapyardContent` syntax. Keep world settings in Task 2's catalogue.
Build on the XML classes, `KnownNames`, validators and value resolver.
Preserve accepted content, validation behaviour and load order.

- For each element and attribute describe its purpose, valid parents,
  allowed children or text, required status, repetition, type, units,
  constraints, defaults and inheritance where applicable. Include
  examples and the effect of invalid input. Record parent-specific
  rules when the same name has different meanings in different places.
- Reuse existing schema facts and validation constants. Keep declared
  defaults separate from the actual source of a loaded value recorded
  in Task 2. Make both available to Task 6 diagnostics and expose the
  metadata to the future wiki generator without loading a game world.
- Extend `KnownNamesTests` and the complete content fixture. Compare
  supported elements, parent-child relationships and attributes against
  the metadata in both directions. Fail on missing, duplicate or stale
  entries. Load examples in valid contexts through the real content
  loader and check representative defaults, overrides and errors.

**Done when** every supported XML element and attribute has a tested
description in each applicable context. Adding syntax without metadata
fails the suite. Existing valid content resolves as before.

### Task 5b — Valid content regression coverage

The [detailed plan](2026-12-15-phase-11-task-5b-valid-content.md) and
[verification results](../Scrapyard-Implementation-Notes.md#phase-11-task-5b-valid-content)
cover the gap found after the Task 5a migration. `CompleteContentTests`
now catches a lost override in a single XML context.

- Preserve the original `Complete/Expected.txt` baseline. Reuse its
  registry dump for a separate, reviewed snapshot of the valid
  `SchemaExamples/Scrapyard` documents loaded together. Keep the
  deliberately invalid examples separate.
- Check the recorded origins of resolved values for both fixture sets,
  including direct and inherited values that happen to be equal.
  Keep the existing XML name and field coverage checks.
- Pin `Workshop/Station.MaxHeightVariation` to the inline entry's
  direct value of `3`. Its `Low` profile supplies `2` if omitted.
  The current loader resolves this correctly. In a scratch run,
  deliberately ignoring the override left all six tests green.

**Done when** both valid fixture sets load cleanly and match the
reviewed expectations. Demonstrate that losing the Station override
fails the test, as does changing only the source of a value.

### Task 6 — Diagnostics and logging

See the [approved plan](2026-12-15-phase-11-task-6-diagnostics-and-logging.md)
and [verification notes](../Scrapyard-Implementation-Notes.md#phase-11-task-6-diagnostics-and-logging).
The implementation passed independent review. All inspections and settings
lists use the clipboard. Single-key operations stay in chat.
Hendrik chose complete clipboard reports for all `/sy show` commands
and settings lists. Remove paging. Keep single-key reads, writes,
resets, debug switches and request errors in private chat.

**Quick status.** Keep `/sy director` read-only and private. Give the
current state and active job count in the first row. Use at most one
more row for the requesting player's travel progress and any current
wait, job or blocker. If there is no requesting player, the summary
alone is enough. Never list other players, job details or theme totals
in this reply. Leave the clipboard untouched. An example with one
job running for another player follows.

```text
SY: Director on, 1 active job
You: 4210/6000 m, cooldown 42 s
```

Keep `/sy director on` and `/sy director off` temporary with a single
confirmation. Update Task 3b's command metadata, examples and generated
help together. Do not introduce a `/sy director copy` form.

**On join.** Once content and owner checks finish and the client is
ready, send a single private line to each joining admin if the server
has errors. Use the same rule for a local host. Stay silent on a clean
load or warnings alone. Do not list errors, counts or mod names, and
never change the clipboard automatically. With the sender included
and timestamps hidden, the proposed notice reads as follows.

> SY: Errors found. /sy errors for details, /sy content for mods.

Use Task 5 registration as the readiness event even with signals
off. Wait for both registration and completion of validation, in
either order. Check admin rights before sending a fixed notice code
bound to the current connection GUID. Require server direction and
the matching GUID, render the fixed text locally and deduplicate
per connection. Never accept arbitrary unticketed chat. Test a forged
notice and replay across reconnects. If a startup failure prevents
registration entirely, retain the existing command failure response
and log the reason the notice could not be delivered.

**On request.** Check admin rights on the server. Produce one readable
plain-text report in stable order for the requested command. Show
mod-relative paths or logical file names only. Check field values
and exception messages for server paths before including them.

- `/sy diagnostics` copies a read-only snapshot of the running server.
  Include the director state, all active placement jobs with progress,
  all connected players and retained offline travel records, and every
  theme attempted this session. Show spawns and attempts per theme.
  Count a spawn when its anchor appears and include selections still
  in flight in attempts. Exclude manual spawns from those statistics.
  Include live and ended cluster counts, pending spawn and loot work,
  signal registrations and delivery statistics, runtime warnings and
  relevant performance counters. Label units and counting periods.
  Keep the other sections available when the director is off or
  unavailable. Do not apply the chat limits of eight players and
  twenty theme rows to this report. Use the shared report limits below.
- `/sy content` lists loaded mods in load order, counts by kind and
  qualified ids. Distinguish active content from rejected entries.
- `/sy errors` groups errors and warnings separately. Include the mod,
  file, definition, field, offending value and remedy where available.
  Keep diagnostics for rejected definitions. If there are no messages,
  say so in chat and leave the clipboard alone.
- `/sy show` copies a read-only inspection using Task 5a's field
  descriptions and Task 2's recorded sources. Include overridden
  profile values and complete slot details in parent reports.
- `/sy settings` copies all world settings. A group name filters the
  report. A full key still shows that setting and its source in chat.

**Clipboard delivery shared with Tasks 9 and 11–14.** Keep chat on 21337,
signals on 21338 and the probe on 21339. Use a separate versioned
message on a verified unused channel. Bind each private response to
the requesting connection, command kind and a fresh single-use request
id. Install pending state before sending to handle a synchronous host.
Require server direction and a matching pending request. Never treat
a chat line or join notice as clipboard data.

Split long reports into bounded, numbered parts. Check size and count
limits before allocation. Reassemble and validate the full UTF-8 report
before writing it once. Reject stale, unsolicited, duplicate or mixed
responses. A newer clipboard request supersedes the older one. On
timeout, disconnect, oversize or failure, discard partial data and
give a short private explanation where possible. Never truncate a
report to the chat limit. Apply the same rule to every clipboard tool.
`MyClipboardHelper.SetClipboard` has no success return. Report
detectable failures and retain a way to retry. If the API cannot
confirm the result, say `Sent to clipboard. Paste to verify.` Test
actual paste on a stock client, including recovery from a failed call.

Test clean, warnings-only and failed loads, repeated readiness callbacks,
reconnect, non-admin denial, two simultaneous admins, Unicode across
part boundaries, missing or reordered parts, overlapping requests,
observable or simulated clipboard failure and a report longer than
one chat message.

Test with more than eight players and enough themes to exceed the old
chat limits. Verify that requesting status as two different admins
shows only each one's own progress and leaves both clipboards intact.
Check the full report against the same snapshot, including active and
failed attempts, offline records, empty queues and an unavailable
director. Reading either view must leave simulation state unchanged.
Update `commands-spawn` and the director status tests to check the
short reply and retain coverage for details in the report. Verify one
brief HUD confirmation on handoff without repeating it in chat.

**Logging and diagnostics**

- Keep the load summary, errors and validation problems in the game log.
  Provide a world log with bounded retention. Proposed policy is one
  file for the current session and one previous session. Errors are
  retained with debug off. Debug adds placement reasons, theme, seed,
  full-precision site and per-theme attempt and success counts. Avoid
  per-frame output. Flush and close on unload. A logging failure must
  leave the simulation running and produce a throttled game-log notice.
- Correct the director status when rounding would imply a trigger was
  reached early. Add a useful warning for unreasonable scatter distances
  without changing valid plans. Confirm the warning threshold in the
  task plan. Preserve the suite's ability to detect director activity
  and errors when routine logging gets quieter.

**Done when** an admin sees one notice on joining a world with errors,
requests the report, pastes it outside the game and can identify the
bad value. A separate content request copies the loaded inventory.
Director status uses at most two logical lines regardless of player count.
An explicit `/sy diagnostics` request copies the complete runtime report.
Debug logging explains a placement without flooding the game log.

### Task 7 — Measure relative placement and export XML

See the [approved plan](2026-12-15-phase-11-task-7-relative-placement.md)
and [verification notes](../Scrapyard-Implementation-Notes.md#phase-11-task-7-relative-placement).
Fixed yaw is included. Live selection follows in Task 8.

Build the geometry and formatter in `Engine` without game state. Test
against `PieceMeasurer`, `PlanJob.Pinned`, `Headings` and the real XML
reader. Follow the game's row-vector convention and retain double
precision until converting to the existing content types.

**Hendrik's fixed yaw request.** With `OnGround="false"` or omitted,
`Yaw` turns about the parent's local Up. A clockwise 90° turn gives
Up (0, 1, 0) and Forward (1, 0, 0). Either explicit axis conflicts
with yaw. Fixed export writes both axes to preserve arbitrary rotation.

- Given a reliable reference grid, recover the piece transform with
  `inverse(grid.ToPiece) * gridWorld`. Compute
  `childWorld * inverse(parentWorld)`. Emit its translation, forward
  and up in the parent's frame (+X right, +Y up, −Z forward).
  Use the definition's actual pivot, footprint and orientation overrides.
  Do not assume the orientation source is the spawn reference grid.
- Fixed mode outputs one `<Pinned>` with `Offset`, `Forward`
  and `Up`. Ground mode produces `<Pinned OnGround="true" Yaw="…">`
  with horizontal offset only. Use planner heading conventions and
  clockwise degrees. Reconstruct the level map relationship for tilted
  pieces where possible. If the heading or map is ambiguous, explain
  the limitation. Ground placement recomputes height and tilt. Do not
  promise the original 3D pose. Reject fixed mode for a child with
  a static grid, as required by the existing placement rules.
- Format invariant, round-trippable XML. Reject invalid frames, numbers
  and degenerate axes. Test rotation in both directions, translations,
  nested pieces, pivot overrides, non-level parents, vertical forward,
  large world translations, changed cultures and repeated measurements.

**Done when** the emitted element can replace the placement inside an
existing slot, pass normal validation and reproduce the intended local
transform through the actual planner. Include the hangar's shifted
pivot, the truck and the quarter-turned wheelbarrow from the
[example structures](../../mods/ScrapyardExample/Scrapyard/Structures.xml).
Compare transforms before physics settles the grids.

### Task 8 — Select live pieces and retain the parent

[Approved Task 8 plan](2026-12-15-phase-11-task-8-live-selection.md) and
[results](../Scrapyard-Implementation-Notes.md#phase-11-task-8-live-selection).
Task 9 connects these world operations to the active camera and chat.

**Primary workflow.** Measure nearby pieces directly when the local
player hosts the world, whether offline or online. Only remote players
need a network request. Distant targets are outside Measure acceptance.

- Accept a supplied camera origin and direction on the world host.
  Use known rays in unit and Torch tests. Task 9 passes the host’s
  active camera ray directly and sends a guest’s ray to the same
  service. Never infer a remote camera from the server’s view.
- Cast from the requesting admin's active camera with a finite,
  bounded ray. Resolve the first valid hit on the server. Check misses,
  obstructions, self hits, unavailable entities and range. Collect
  mechanical connections only. A parked vehicle attached by connector
  or locked gear remains a separate piece.
- For tracked pieces use `ClusterTable.Find`, cluster id, piece index,
  structure key and original prefab grid index. Check the surviving
  reference against `PieceBuilder` and the loaded measure. Handle moved
  subgrids, incomplete pieces, index −1, missing definitions and mixed
  tracked groups explicitly. Refuse an ambiguous mapping and explain
  which grid or definition could not be resolved.
- For pasted or hand-built groups measure current blocks using existing
  frame rules and deterministic tie handling. Label this path in the
  result. The optional `as <structure>` argument reads an existing frame
  for that measurement only. It never edits the structure. Apply no
  spawn processing to the live grid. Explain when helper blocks affect the box.
  Task 11 extends keyed measurements to account for removals in a
  snapshot while leaving the world and physical support survey intact.
- Keep one parent per admin connection. Resolve its current pose again
  when measuring a child. Reject self-measurement and invalidate a stale
  selection on close, split, merge, lost access or unload. Keep the
  parent for another child after success. No selection in world saves.

**Automatic placement.** Check the whole child mechanical group first.
Hendrik requested this during the Task 1 station check. If any grid
is static, choose `ground` and explain that static pieces require
ground placement. This also applies when the author hits a moving
subgrid of a station or the resolved structure requires static
placement. Skip support rays. Reject explicit `fixed` for this child
without changing the parent, batch or clipboard. Ground placement
still requires valid gravity, heading and frames. The separate Ground
preview in Task 13 still samples terrain for static pieces.

For a fully dynamic child, check its current support on the server
on each unqualified measurement. The saved cluster table does
not retain the original placement mode, and an author can move a piece
after it spawns. Sample the live underside, including wheel subgrids,
along local gravity. Ignore the entire child mechanical group. For
each ray use the nearest external surface within the contact tolerance.
A floor between the child and the terrain counts as grid support.

Before choosing the contact tolerance and minimum count, repeat the
resting plate test at the original site and at nearby offsets. Explain
the nine missing terrain hits out of sixteen, or treat readings that
could hide mixed support as uncertain. Test gaps just inside and
outside 0.10 m on either side of the underside. Ignore unrelated
objects above the window. A detected external grid or terrain surface
overlapping the underside beyond the window makes the column uncertain.
Do not infer ground from terrain behind that deck. Include a multi-block
subgrid whose collision shape extends beyond its occupied cells.
Resolve the exact block or report ambiguity without guessing.

| Reliable support evidence | Result |
| --- | --- |
| Terrain only, such as a dumpster beside a building | `ground` |
| Grid only, such as a hangar floor or a truck bed | `fixed` |
| Both terrain and grid, too few contacts, no usable gravity or unreliable readings | Explain the uncertainty and offer `/sy measure ground` or `/sy measure fixed`. Preserve the parent and clipboard. |

Support determines only the mode. Never replace the selected parent
with the supporting grid. Explicit modes bypass support detection
and still require valid selections and frames. Validate placement XML
only for exportable pairs. Reject conflicting mode arguments. Run probes only on request, never per frame.

**Done when** Torch covers real multi-grid pieces, an overridden tracked
hangar, a hand-built fallback, mechanical grouping, a missing grid and
selection cleanup. Unit tests cover independent admins, stale ids,
ray order, self hits, missing contacts, mixed support and both overrides.
Test a static station selected through its moving subgrid, refusal of
an explicit fixed pin, and a separate dynamic vehicle parked on the
same station floor. Only the vehicle should use fixed placement.

### Task 8a — Prefer a static grid for measurement

See the [Task 8a plan](2026-12-15-phase-11-task-8a-static-reference.md)
and [results](../Scrapyard-Implementation-Notes.md#phase-11-task-8a-static-measurement-references).
The real bridge split into two static sections during processing.
Aim at the original section. A detached fragment has no prefab index.
This subtask precedes chat delivery. Keep Keen's spawn reference
and the authored pivot unchanged. Use a surviving static grid as the
measurement reference when available. Picking the static bridge in
Rail Bridge 1A should recover the structure frame even after a separate
cart moves. Picking the cart measures the cart and its attached
wheels. When either role is an independent prefab group, return the
values and the owning structure with a measurement-only status.
Never produce XML for that pair. Warn that other groups spawn in
their authored positions when measuring the complete structure.
Provide typed facts for both HUD rows and preserve motion warnings.

Distinguish groups that were separate in the processed prefab from
damage to a group. Verify the original group against tracking and live
mechanical membership. Require the reference group to remain intact
for an authored result. Check selection lifetime, the exported pin
and unchanged spawning on the real bridge. Keep support calibration
and chat delivery separate.

### Task 9 — Deliver the measurement to the requesting client

See the [Task 9 plan](2026-12-15-phase-11-task-9-measurement-delivery.md)
for command forms, selection lifetime, clipboard ownership and player checks.
[Task 9 results](../Scrapyard-Implementation-Notes.md#phase-11-task-9-measurement-delivery)
separate automated evidence from stock-client observations.

Run the hangar workflow as a local host both offline and online.
Pass the active camera ray directly to the Task 8 operation. Exercise
this with signal registration unavailable. Keep any remote guests’
requests and results separate from the host’s.

Use the existing command parser and admin checks. For remote guests,
extend the Task 6 request and clipboard path with distinct message
kinds for camera requests and structured measurement results. A
report response cannot satisfy a measurement request or vice versa.

- Correlate requests to a local session or remote connection and a
  fresh, single-use request id. Install pending state before a
  synchronous host reply can arrive. Check permissions on the world
  host before doing work. Bound message lengths, numbers, text,
  outstanding requests and timeout. Treat camera input as untrusted.
  No stateful work on a worker thread.
- Accept clipboard output only for the originating admin’s explicit
  pending measurement. Match the request and its delivery path. A
  direct host request accepts only its local result. A remote request
  requires a reply from the server.
  Send only validated placement data and format XML on the client
  with the tested formatter. Reject replayed or unsolicited replies.
  Clear pending state on cancel, timeout, disconnect or unload.
- Distinguish an exportable measurement, a measurement-only result and
  a failure in local and remote replies. Report both roles, hit and
  reference grids, frame sources, counts, mode, reason and warnings.
  A measurement-only reply includes numeric values and why the part
  spawns with its owner. Reject an inconsistent export flag or payload.
  Only an exportable pair may reach XML formatting or clipboard retry.
  An ambiguous result sends no clipboard payload.
- Give private command feedback until the HUD is available. Prefer
  on-screen selection feedback when visible. Keep detailed remedies
  available in command replies without echoing the panel. Use Task 6
  copy feedback only after a real clipboard call.
  Follow Task 6 for observable clipboard failures and retry. Never
  submit an error or partial XML to the clipboard.

**Done when** the same workflow works offline, as the local host of
an online world and on a stock client connected to a dedicated server.
Cover non-admin denial, malformed requests, late replies, clipboard
failure and repeated requests with supplied transports. Seed the
clipboard and verify it survives an independent group in either role,
including a late reply from an earlier exportable measurement.
On the stock client, aim from a cockpit and then through a camera block
at distinct known targets within range. Verify a positive hit from each
view against the server's grid ID and, when confirmed, the block cell.
Accept a definite grid hit for measurement even if the exact block
cannot be identified. Keep refusing ties between grids and preserve
the first obstruction. Also start a ray inside
the viewer's own grid. Record the first obstruction and check the
self-hit rule before accepting a target beyond it.

### Task 9a — Recognize support under irregular builds

Use the [Task 9 player findings](../Scrapyard-Implementation-Notes.md#phase-11-task-9-measurement-delivery)
to calibrate support detection on ships, rovers and plain hulls.
Preserve explicit fixed and ground placement. Treat the choice of
mode separately from Task 10a's saved wheel clearance.
Retain the [supporting grid identity](2026-12-15-phase-11-task-9a-irregular-support.md#preserve-the-supporting-grid-for-the-handheld-tool)
in the server survey for Task 12. Keep chat's explicit From requirement
and leave the selected parent unchanged.

Use the [calibrated survey](../Scrapyard-Implementation-Notes.md#phase-11-task-9a-irregular-support)
for dynamic children. If competing terrain under an overhang remains
unresolved within 24 positions and 72 casts, ask for a mode. Keep
From and the clipboard. Explain that ground recomputes pitch and roll.
Keep the unique supporting grid separate from the chosen parent.

### Task 10 — Draw measurement selections

See the [Task 10 plan](2026-12-16-phase-11-task-10-drawing-previews.md)
for From and Measured, private delivery and the authoring checkpoint.
Spawning does not create a drawing or change either selection.

Draw only for the requesting admin. Give each selection a distinct
colour, an oriented footprint box and a marked bottom face.
Pair the drawings with short on-screen labels for **From** and
**Measured**. Identify the grid hit and show which grid defines the
frame when different. Show group count, source, placement mode and
any measurement-only or respawn warning. Keep From visible without
a timer until cleared, replaced or invalidated. Show Measured for
1,200 simulation ticks after confirmation (about 20 seconds at normal
speed). Clear old values on the next attempt or invalidation. Expiring
Measured must leave From intact. Keep the request and access deadlines
unchanged. Follow the measurement reference,
including the bridge when the spawn cart moves. Distinguish the
authored box from a live part's bounds. Hide stale graphics when
replication is lost. Keep the preview independent of signal settings.
The persistent Text HUD API panel arrives with Task 12.

**Done when** the player can identify both boxes and their bottom
faces, change parents, clear, leave and rejoin without
stale drawings. Verify missing camera, moving grids, partial startup,
two resolutions and no drawing on a dedicated server. Measure drawing
cost with no selection and with both pieces visible. Check both roles
on the bridge and a wagon, a hit on a wheel with the chassis as its
reference, and two wagons with the same name. The correct labels and
restriction must be understandable without relying on colour.

**Acceptance checkpoint after Task 10.** Use the chat path for the
car-in-hangar round trip from Task 16 steps 1–2. Verify its settings,
signal, diagnostics and non-admin checks in step 3. Record the results
and review this milestone independently of the handheld item. Keep
Tasks 11–16 in scope and repeat affected checks at closeout.

#### Queued follow-up — Private alerts and clearer settings

See the [approved plan](2026-12-16-phase-11-task-10-feedback.md)
and [verification notes](../Scrapyard-Implementation-Notes.md#task-10-private-alerts-and-clearer-reports).
This work precedes Task 10a. Prefix private chat replies with `ERROR` or `WARNING` and show
one short local HUD notification in red for errors or amber for warnings.
Keep the explanation in chat so the player can read it after the notice
expires. Keep success messages free of alerts and preserve clipboard behavior.

Use the same severity rules for settings, permission refusals, measurement
and other commands. Keep delivery private. Keen's scripted colored chat
broadcasts the payload before filtering by recipient. Verify available
HUD colors in the stock client and keep the text meaningful without color.
Check the conflicting settings edit, a warning and a normal success on
host and guest. Preserve the existing once-per-connection join notice.

Use the same value formatting for single-key chat queries and grouped
or full clipboard reports. When the running and saved values agree, show
the value once with its source, such as `Signals.Enabled = true (world)`
or `Signals.Enabled = false (default)`. Omit redundant `active` and
`startup` labels. When values differ, lead with the running value and
explain the difference, for example `Director.RunIntervalTicks = 60 ticks (default, pending 120 from world)`
or `Director.Enabled = false (temporary, saved true from world)`. Preserve meaningful
source changes, temporary overrides, invalid values that fell back to
defaults and unavailable services. Verify both true and false, pending
changes before and after reload, and reset to the default.

Add `/sy diag` as an alias for `/sy diagnostics`. Route both spellings
through the same admin check and private report delivery. List the alias
in help and test that each spelling copies one diagnostics report.

In `/sy content`, keep the summary compact and add counts beside each
active definition and its source file. Count accepted entries after
validation and extension merging. Show loot rules and block selectors,
datapads, processing rules split by operation, pool entries, and theme
anchors and slots separately. Count each slot once regardless of how
many pieces it can spawn. Keep rejected entries visible separately.
Check the example mod, an extended definition and a rejected entry.

### Task 10a — Investigate wheel clearance on fixed pins

After the Task 10 checkpoint, reuse the hangar test before Task 11
starts exporting several pins at once. Compare pivot coordinates
from the test records without requiring a visual marker. The
[Task 8a findings](../Scrapyard-Implementation-Notes.md#phase-11-task-8a-static-measurement-references)
show a 311 mm difference in planned axle height in a controlled case.
The in-game probe measured one tyre. Actual clipping or ejection on
respawn remains unverified.

- In a disposable world, measure a manually placed vehicle on a
  hand-built deck. Save it as a separate prefab, reload the fixed pin
  and spawn the pair elsewhere. Check which wheel poses survive saving
  and loading. Compare matching poses with both directions of the
  0° and 45° mismatch. Keep suspension travel separate from wheel roll.
- Compare a second wheel size and a tracked vehicle. Record the pivot,
  axle height and tyre clearance relative to the deck when measured,
  as planned, at spawn and after settling. Distinguish a box below the
  deck from a tyre penetrating it. Record any jump, damage or ejection.
- Reuse [Task 9a's wheel checks](../Scrapyard-Implementation-Notes.md#phase-11-task-9a-irregular-support)
  on half-block and full-cube floors near terrain. Include both grid
  sizes and the large 3×3 tyre. At each wheel angle compare the
  survey's cylindrical bounds with the outermost tread, the box used
  for the pin and the respawned pose. Record the terrain clearance
  bound, automatic mode and supporting grid before and after the
  round trip. If they change, check whether wheel geometry, suspension
  or nearby terrain explains the difference. Assess whether one wheel model could serve
  both clearance checks and placement. Use the measured tread radius
  in that comparison and identify the limits for custom wheels.

**Experiment — Can we detect a fixed pin clipping into its parent?**
Reuse the hangar and deck in the disposable world. Compare whole-piece
boxes with occupied cells and simple shapes for wheels, slopes and
half blocks at the planned pose. Where the parent is already in the
world, try bounded physics raycasts against its collision surfaces.
Record which checks work before either grid spawns, which need a live
parent and which can only diagnose a placement after spawning.

Use a truck parked inside the hangar and tyres resting on the deck as
controls. Deliberately lower a tyre into the deck and move a wing into
a pillar by known amounts. Compare predictions with observed clearance
and motion at spawn and after settling. Count false alarms, missed
penetrations and uncertain results separately. Record cost and ray
counts. A clear sample alone cannot prove the whole vehicle fits.
Report whether the checks could support an author warning. Keep the
experiment out of production placement and validation.

**Done when** the evidence shows which ordinary authoring steps can
produce a gap or overlap and how reliably. Recommend author guidance,
a warning or a separately planned change to live and prefab measurement.
Flag implications for batch export and Task 13's terrain preview.
Leave pivot and spawn behaviour unchanged during the investigation.

### Task 10b — Wheel roll and placement

[Approved Task 10b plan](2026-12-16-phase-11-task-10b-wheel-roll.md) · Before Task 11.
Hendrik suggested treating a supporting wheel
as if its roll were 0° when calculating the pivot. Try the same rule
for every recognized wheel in both live measurement and prefab loading.
An unloaded wheel can also set an extreme of the box, and the loader
has no live contact evidence. Preserve the actual wheel transforms,
hub positions, steering, axle tilt and suspension travel.

Compare a zero-roll box with a cylinder derived from Task 9a's wheel
geometry. Use the resolved `Wheel` type for the pivot, including modded
wheels. Retain all other blocks, the full occupied boxes and the
separate live support checks. Account for `−Box.Min.Y` on both sides
of current ground measurements, including authored vertical pivots
on builds without wheels. Check matched and mismatched rolls on
slopes. Document height changes with an explicit `Footprint`,
including rectangular modded wheels.
Reuse the [Task 10a captures](2026-12-16-phase-11-task-10a-results.md)
to check vertical and horizontal shifts, including the case where
the chassis sets the bottom. Keep physical clearance separate from
pivot stability. Follow the approved plan for implementation and replay.

### Additional authoring tools

Use the same private admin checks, selection rules, drawing limits
and explicit, correlated clipboard requests as Tasks 6 and 8–10.
Scope state to the requesting connection. Clear stale selections and
previews on lost access, disconnect or unload. Bound work per tick
and cap overlay size. Explain incomplete previews. Apart from explicitly
granting the tool, leave live grids, inventories, content files and
gameplay random draws alone.

### Task 11 — Batch measurement

See the [detailed plan](2026-12-16-phase-11-task-11-batch-measurement.md).

- Keep single-pin commands and explicit From. With a parent selected, `add`
  captures one child's current relative placement using Task 8's
  support detection or a manual override. Retain the measured values
  in selection order. For a chat command, show the index, structure
  and mode on one line. For a tool action, update the panel once.
- Refuse a batch under an independent prefab group and refuse one as
  a child. Explain that it spawns with its owning structure. Never
  substitute the owner key. Leave the existing batch and clipboard
  intact on refusal. Revalidate the parent before exporting.
- Use the tracked definition or an optional explicit `as`. For an
  untracked child without `as`, apply a unique exact structure or
  prefab name match before measuring. Show the choice on the HUD.
  Otherwise keep the live frame and mark the reference with an
  editable grid-name placeholder that cannot resolve accidentally.
  Include a fixed XML reminder and explain when to remeasure. Warn
  about a matching parent definition that would change a plain From.
  Allow distinct instances of the same structure. Reject duplicate
  selections of the same piece. Failed additions leave the batch intact.
- For explicit `as` in either role and matched children, derive
  orientation from the original build, then apply removal rules
  virtually for placement bounds and pivot. Compare with the saved
  frame and warn about remaining differences and extra prefab groups.
  Check planned poses against original builds with helpers attached.
- Export one direct `<Slot Ref="…">` per child with its `<Pinned>`
  placement. Escape and qualify ids as needed. Do not infer pools,
  probabilities or nested slots. Support undo and repeat export.
  Refuse a parent change with a nonempty batch until explicitly
  cleared. With the same valid parent, frame drift beyond tolerance
  blocks further additions but allows undo and unchanged export with
  a warning. Invalidate the batch if its parent becomes invalid.
- Bound batch count and bytes. Never copy a partial export. Test
  failed adds, undo, selection changes, separate admins and XML
  round trips. Reproduce the hangar's truck and wheelbarrow together.

**Lines.** No separate line tool proposed. Measure the first panel
relative to the parent in ground mode. Reuse its horizontal offset
and yaw in a `<Line>` and choose the direction relative to the panel.
For example, `<Line Yaw="90" Direction="90"><Offset x="24" z="-12" /></Line>`
continues to the panel's right with zero gap. The planner accounts
for both level footprints and their pivots. Set `Gap` in metres for
extra space between successive footprints along the line.

### Task 12 — Equip the SY Authoring Tool

**Possible later addition.** Consider highlighting the pivot and
rotation axes while the authoring tool is equipped. This is outside
the current phase commitments and would have no chat command.

Ship a distinct, reusable **SY Authoring Tool** item in the core.
No crafting recipe, loot entry or automatic grant. `/sy tool` checks
admin permission on the server and grants only to the caller's live
character. Check capacity, confirm actual inventory insertion and
avoid duplicates in the same inventory. Report a missing body, full
inventory or existing tool privately. Possession never grants access.
Check permissions on every action, including after an item transfer.
Keep the item hidden from non-admins in the G menu, including search,
Character Tools and the combined character category. Default to
non-public in the definition. On a client expose only this item to
the current admin and refresh on permission changes. Check the menu
after reopening it. Leave vanilla tools visible. Visibility does not
revoke an existing shortcut or remove inventory items.
Creative toolbar access may bypass an inventory grant. Treat the item
as an input device only. If Task 1 cannot demonstrate harmless input,
retain the chat workflows, document the exact effects and bring the
item decision back to Hendrik. Do not mark the item accepted or drop
it from scope on the strength of the chat tests.

**Hendrik's decision — persistent tool HUD.** While an authorized
player has the tool equipped, keep one small private panel visible
during gameplay, even with no target. Update it in place on a tool,
mode, binding or selection change. No chat or timed notification for
cycling modes. Put the tool and mode first. In Measure, give the two
roles separate rows in the same panel. Keep the retained **From**
visible. Show **Measured** for the last confirmed target while its
preview is current. With no measurement, show the next action. Use
one context row for other tools when sufficient.

Example after hitting a wagon wheel, with illustrative grid labels
and default bindings

```text
SY   Measure / Measure
From      Rail Bridge 1A · static bridge
Measured  Hopper Wagon #2 · wheel → chassis
Fixed     X +3.0 m   Y +1.2 m   Z −4.0 m
Measure only · Wagon spawns with Rail Bridge 1A
LMB Measure   RMB Mode   R Tool
```

Show the hit grid first and the measurement reference when different.
Use the same role names and colours as the preview. Integrate the
Task 10 labels into this panel while equipped. Keep both world boxes.
Distinguish identical names with stable short IDs. Give a clear
reason when either role prevents export, with a split and remeasure
hint. When the complete structure has other groups, warn that they
respawn at their original positions. Use the actual result values
and units. Keep the restriction visible ahead of optional detail.
Aiming alone must never replace a confirmed selection or update the
measured values. Hide old numbers when the preview expires or a new
attempt starts. In Add mode keep the batch count visible.

Use the actual bindings. Show the next action or missing selection
when no parent is set. Ground shows the trial offset with units.
Keep names on one line, limit their width and display user text
literally. Use a padded translucent background with readable contrast.
Test a corner clear of the crosshair, toolbar, chat and Build Info's
own boxes. Hide the panel on unequip, death, loss of access, hidden
HUD and world unload. Refresh on return to gameplay or re-equip
using the remembered choices. Keep hints and stored choices separate.

**Required dependency.** Use [Text HUD API](https://steamcommunity.com/sharedfiles/filedetails/?id=758597413)
for the equipped tool panel. [Build Info](https://steamcommunity.com/sharedfiles/filedetails/?id=514062285)
is a reference only. In the installed Build Info sources,
`Features/TextGeneration/TextGeneration.cs` measures the text and
sizes the background. `Systems/TextAPIHandler.cs` pairs a reusable
`HUDMessage` with a `BillBoardHUDMessage`. Use the library's own
`HudAPIv2` client interface.

- List Text HUD API as a required item on the core's Workshop page.
  Include it in local and dedicated test worlds and document it in
  the installation instructions. The interface file alone cannot
  render the panel. Keep the Phase 10 signal HUD unchanged.
- Register once per client session. Wait for the registration callback
  and check `Heartbeat` before using API objects. Reuse the text and
  background, set persistent lifetime, measure with `GetTextLength()`
  and adjust padding for the viewport. Update visibility together.
  Recalculate on screen changes. Handle late registration without
  duplicate panels. Release messages and close the API on unload.
  No renderer on a dedicated server.
- If registration is delayed, wait for the API. If it fails, log a
  clear diagnostic naming Text HUD API and its Workshop ID. Do not
  draw a fallback panel or repeat tool state in chat or notifications.
- Verify the dependency loads and the panel works on both host and
  remote clients. Check 16:9 and ultrawide, HUD toggles,
  long names, daylight and re-equipping. Leave the tool idle past
  the notification timeout and confirm the panel remains visible.
  Confirm rapid switching leaves a single current panel. Check
  coexistence with Build Info when available.

**Proposed controls.** Use the player's bound **Reload** action
to cycle Measure → Loot → Ground → Processing → Measure. **Right-click**
cycles modes within the current tool. **Left-click** performs one
action per press. Show a binding hint if Reload is unassigned. Do
not change the player's controls. Ignore conflicting presses instead
of applying an action while changing tools.

Refresh the displayed hint when returning from Controls with the item
still equipped. Change Reload, clear it and restore it without putting
the tool away. Verify the hint and actual input after each change.

| Tool | Modes in right-click order | Left-click actions in the same order |
| --- | --- | --- |
| Measure | From, Measure, Add, Export | Select a parent, measure with the selected parent or preview and confirm an automatic parent, append a child, copy the batch. |
| Loot | Inspect, Preview, Overlaps | Copy a block selector, highlight rule matches, isolate blocks matching multiple rules. |
| Ground | Inspect, Lower, Raise, Copy | Sample the aimed piece, decrease or increase its trial offset, copy the resulting attribute. |
| Processing | All, Removals, Clears | Preview both effects on the aimed piece or show only removals or inventory clears. |

Implement switching, recall and Measure in Task 12. Each of Tasks
13–15 adds its tool to the cycle when functional. Skip unavailable
tools. Keep chat access to the underlying operations, including
manual placement overrides, named rule sets, exact offsets, undo
and clear.

**Remember choices per admin for the current world session.** First
equip starts in Measure / From. A successful From switches to Measure.
Add stays active for repeated selections. Export needs no target and
preserves the batch. Switching tools restores the last mode of the
destination tool. Re-equipping restores the last tool and its mode.
Keep this state per player, independent of the item instance. Retain
the parent, batch and trial offset while their references remain valid.
Revalidate before acting. If a target is missing, keep the chosen mode
and explain which selection is needed. Never silently retarget. Clear
state on lost access, disconnect or world unload.

**One authoring workflow for chat and the tool.** Wire button presses
to the same typed operations as chat. Where an operation still lives
inside a chat handler, extract it once and call it from both inputs.
Keep command parsing and chat formatting at the chat boundary.

- Share the existing `MeasureClient`, `MeasureServer` and
  `SelectionService` for each session. Preserve direct host calls and
  authenticated guest requests. Use the same access checks, group and
  frame resolution, support survey, pin generation and XML export.
- Keep one confirmed From, Measured result, batch and clipboard
  authorization per author. Reuse Task 11's batch operations. Extend
  the existing request and result handling for the temporary parent
  proposal below. Keep unconfirmed proposals separate.
- Feed the equipped panel from the same typed roles, notices and
  measurement reason as chat and the Task 10 previews. Reuse
  `MeasureView` for grid bindings, world boxes and visibility checks.
  Replace the detail labels with the panel while equipped. Switching
  displays must never repeat a survey, create a second drawing or
  restart the Measured timer.

Only an explicit copy action authorizes a clipboard
response. Switching, aiming and re-equipping never select, repeat a
request or copy. Cancel pending tool actions on unequip and ignore
stale responses. Require a fresh press after returning to the tool.

Ignore input while typing, in menus, paused, operating another
device or holding another item. Hide tool hints immediately on
unequip. No grid edits, block interaction or physical effects.
Test switching items with a button held, cancellation, loss of admin
rights, death, respawn, reconnect and a non-admin holding the item.
Record whether creative tools are enabled during the Survival grant
and verify inventory and equip behaviour with them disabled.

#### Optional From for a single handheld measurement

In Measure mode a selected **From** always wins. Label it `selected`
and keep the existing single press to measure and copy an exportable
pin. A crate on a truck can be measured relative to the hangar the
author chose. Losing or failing to refresh that selection must stop
the action. Never retry it with an automatic parent.

With no From, the author can switch directly to Measure. The first
press asks the server to inspect the aimed dynamic child. Only a
[unique supporting grid](2026-12-15-phase-11-task-9a-irregular-support.md#preserve-the-supporting-grid-for-the-handheld-tool)
can supply a temporary parent. Resolve that grid just as an explicit
From on it would, including its whole mechanical group, tracked
reference, live frame and export restrictions. Keep the physical
support distinct from the reference. Never infer a structure override
or promote an embedded part to its owner. Reject an invalid parent,
terrain, mixed, ambiguous or unknown support, static children and
multiple supporting grids with a short reason and a From hint.

Show both proposed roles on the private panel before confirmation.
For example, with the default binding and an exportable pair

```text
SY   Measure / Measure
From      Truck (automatic)
Measured  Crate
LMB Confirm fixed and copy   RMB Mode
```

Keep the preview distinct from confirmed measurements. For a part
in either role say `Measure only` and omit the copy promise. Preview
never writes to the clipboard or updates the retained From, confirmed
values or batch. No survey on aim or draw. Require a visible, current
panel and a second deliberate press on the same child to confirm.
Use the existing explicit From workflow if the panel is unavailable.

Bind the proposal to the admin, session, request and both identities
with a short expiry. Design separate preview and confirmation requests
in Task 12. Preserve the existing chat generation checks. Both presses
require the server and client to agree there is no explicit From.
Pending or unacknowledged selection changes block this path until
resolved. At confirmation recheck access, aim, support identity,
both groups and frame mappings on the server. Measure the fresh pose.
If anything invalidates the proposal, discard it without copying or
silently switching parents. Consume confirmation once. Cancel on
Clear, a new selection, changed mode or tool, hidden HUD, unequip or
session loss. Ignore stale replies. Keep only the normal short-lived
result preview. The next measurement needs a fresh proposal. Chat,
manual overrides and batches still require an explicit parent.

Use Task 9's shared clipboard permission for confirmation. A preview
cannot authorize a copy. Race delayed confirmations against reports,
chat measurements and batch exports in both orders. Only the latest
authorized copy may write. Test lost From and Clear acknowledgements,
a pending selection and an explicit From invalidated during a request.
None may start or complete automatic measurement. Check that the
confirmed preview expires even with no retained From.

Test a car on a hangar deck and a crate on a truck inside the hangar
on host and guest. Compare confirmed XML with explicit From on the
same support. Select the hangar explicitly and verify the crate now
uses the hangar. Check both subgrid and tracked references, multiple
platforms, terrain, restricted parts, a changed support between
presses, cancellation, stale replies and a held click. Seed the
clipboard and verify no premature copy, persistent From or batch entry.

#### Tool acceptance

On host and guest, select From in chat and measure with the tool,
then reverse the inputs. Add in one interface and export in the other.
For unchanged poses, verify identical XML and one copy per export.
Check that clear and invalidation reach both interfaces. Equip and
unequip during a preview. From stays current and Measured expires at
its original deadline. Verify no extra pick, request or clipboard write
from switching displays and no network loopback for the host.

**Done when** an admin can grant and equip the item, measure a vehicle,
add several children and export the batch without further chat commands
on a host and a stock dedicated client. Check the same targets give
the same XML through chat. Verify no repeated action on a held click.
Confirm the panel persists during use and disappears on unequip.
Verify both role rows, the group owner, measured values and the
restriction when only one side is exportable. Swap the roles. Confirm
no false copy status, clipboard write, batch addition or duplicate
chat output. Check that long names cannot hide the warning.
Test per-tool mode recall with supplied inputs, including two admins,
an item transfer and a target invalidated while the tool is put away.

### Task 13 — Ground contact

Use the planner's full terrain sampling and standing rules at the
piece's current horizontal position and heading. Draw the predicted
bottom, sample heights and clearance or burial. Distinguish the
predicted placement from the live pose and from the support rays
used by `/sy measure`. Explicitly label a hypothetical ground placement
for a piece resting on a grid.

Hendrik could barely see the probe's green contact marks under the
wheels. Keep the actual contact point precise and add a high-contrast
indicator visible beside the tyre. Check legibility on bare terrain
and a deck from a normal standing view, including in daylight.

Ground / Inspect selects the trial piece and starts with its effective
offset. Lower and Raise adjust the selected preview by a proposed
0.25 m per click. Show the resulting value. Copy uses that same
preview. Recheck the target and terrain if it moved while unequipped.
Allow a trial offset without moving anything. Report ineffective
offsets (lifting static pieces or sinking fully dynamic ones), failed
terrain checks and missing planet data. Only copy a valid current
result on request. For large footprints budget the computation and
thin the drawing while retaining the extrema. Compare with actual
planner results on flat and sloping terrain, including the example
silo's `GroundOffset="-1.5"` and a dynamic vehicle.

### Task 14 — Loot rule authoring

Resolve the exact aimed inventory block and copy a valid `<Block>`
selector using its definition type and subtype. Use the loaded loot
rules for a known piece or an explicitly named set for a pasted grid.
Loot / Inspect copies the selector. Preview and Overlaps only draw
results. Check both views against the same set of candidates.
Preview eligibility with the same filters and comparisons as the
loot pipeline. Show unmatched blocks, matches by rule and overlaps.
Explain that a later rule can still select a block skipped by an
earlier one. Do not roll loot or claim a match guarantees a fill.

Round-trip the selector through the content reader. Check an inventory
block on a multi-block subgrid, an ambiguous hit that must not copy,
a non-inventory block, an unmatched subtype and the example small
cargo container matched by two `BasicLoot` rules. Verify inventories
and pending loot are unchanged.

### Task 15 — Prefab processing preview

Apply the existing rule matchers read-only to the aimed mechanical
group. Use the structure's resolved processing set or an explicitly
named set. Highlight removals and inventory clears separately, with
removal taking precedence. Use the same result for All, Removals
and Clears. Filtering changes only the display. Show counts and the matching rule for
the aimed block. Explain that an already processed spawn cannot show
blocks it has lost. Use an unprocessed paste for a before-spawn check.

Compare predictions against processing a separate cloned prefab in
tests. Cover `StripLegacyHelpers`, matching by custom name and type,
overlapping rules and untouched blocks. Verify no real blocks or items change.

**Potential splits.** Investigate highlighting sections that may
detach when virtual removal cuts their last connection within a grid.
For example, a `DeleteThisBlock` helper might be the only link holding
debris to a building. Compare the preview with the existing
`Scrapyard Test Split` fixture and a hangar that stays connected.
Flag the risk without predicting which parts will fall or settle.
Keep all surviving sections in Task 11's pivot and bounds, since
the game checks for disconnected parts after spawning.

### Task 16 — Stock-client acceptance and closeout

1. Use a disposable creative world and a clean copy of example content.
   Spawn the hangar and vehicle. Record the original XML and a known
   pose. Grant and equip the authoring tool. Select the hangar,
   measure the vehicle, then deliberately move
   and rotate the vehicle and measure again without reselecting.
2. Replace the existing pinned element in the disposable content with
   the second result. Load the world again. Spawn and compare the
   planned pose with the measured one. Verify automatic fixed mode on
   the hangar floor and truck bed, and ground mode on bare terrain.
   Select the static hangar as a child and verify that it requires
   ground placement. Check that mixed support on a dynamic child
   prompts for a choice without altering the
   clipboard. Retry with each valid manual mode using the same parent.
   Confirm the parent persists until cleared and only the requesting
   client receives the result. Inspect a wagon against its bridge and
   then reverse the roles. Check both HUD rows and a measurement-only
   result with unchanged clipboard. Repeat with a separately spawned
   truck in a hangar to verify ordinary export remains available.
3. On a dedicated server verify registration while signals are off,
   live switch changes, reset to built-in defaults, an edit that takes effect
   on next load, persistence, invalid input and a conflicting manual
   edit. Check the join notice with a known validation error. Verify
   the previous clipboard survives joining and `/sy director`. Check
   that `/sy diagnostics`, `/sy content`, `/sy errors`, `/sy show` and
   settings lists each copy the report only to the requesting admin.
   Check that key queries and edits leave the clipboard alone. Test a real non-admin
   connection in this phase. With one account, use the disposable
   player server with temporary admin access removed, check effective
   permissions on rejoin and restore the original configuration after
   the run. Verify no admin notice, file change, signal switch, report,
   clipboard write or admin command access. After Task 12 also verify
   denied tool grants and actions. Record simultaneous-player gaps
   separately.
4. Leave Measure in Add with one child collected. Switch to Loot /
   Overlaps, put the item away and re-equip. Verify Loot / Overlaps
   returns. Switch back to Measure and verify Add, the same parent and
   one child. Add another and export without reopening chat. Reload
   the pasted slots and compare placements. Try the Ground controls,
   copy a loot selector and check all Processing filters on a raw paste.
   Repeat switching with a remapped Reload key. Verify private display,
   cleanup and unchanged live grids, inventories and clipboard except
   for requested copies.
5. Re-run the full suite. Compare unconfigured worlds with the Phase 10
   baseline. Record the build and actual game versions, settings file
   location, results and any gaps. Obtain an independent phase review,
   address findings and update the design, notes, roadmap and handoff.

## Decisions to settle before the relevant task

| Topic | Recommendation for review |
| --- | --- |
| Timing of chat edits beyond the signal switch | Use the application points above. Expand live settings only where every consumer can change consistently. |
| Conflicting file edits before Task 4 | Reload to adopt the external change or restore the previous file and retry. Omit a destructive overwrite command. |
| Handheld item after Task 1 | Require harmless input and server authorization even in creative. Review any unavoidable effects with Hendrik before proceeding with the item. |
| Scope checkpoint | Review the settings and chat measurement milestone after Task 10. Keep the handheld tool and previews in Phase 11. |
| Content reload | Defer it. Restart the world for changes to content files. |
| Support detection | Use Task 1 observations to choose ray count, contact tolerance and the evidence required for automatic selection. |
| Debug output | Keep errors and summaries in the game log and detailed traces in bounded world logs. |

## Delivery and verification

- Codex implements, Astra reviews independently from Task 5a onward
  until Hendrik changes the assignment, and Hendrik approves
  commits. Detail each task's files, tests, limits
  and unresolved decisions before implementation. Follow
  [CLAUDE.md](../../CLAUDE.md) and the [handoff](2026-12-15-phase-11-handoff.md#working-agreement).
  Review the plan before implementation. Obtain approval for the plan
  commit and for the reviewed results. Keep code and documentation
  commits separate. No push without a request.
- Keep C# 6, LF and the existing `Engine` / `Game` split. Confirm game
  calls against the installed binaries and distinguish read-only findings,
  automated results and player observations. Use fresh independent
  reviews for plans, results, re-checks and phase closeout.
- For each implementation task run
  `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590` against
  `SY-Torch-DevServer`. Preserve the two starts, case list checks,
  log checks, run id, report and timestamps. Register new game cases in
  both lists. Isolate settings and logs across runs because replacing
  the suite world does not necessarily remove world storage. Do not
  edit files during a run. The Phase 10 reference is 2915 unit tests
  and 38 Torch cases, with zero warnings and errors.
- Use `SY-Torch-Player` separately on loopback for hands-on tests.
  Reuse the [registered test items](../../tools/WorkshopTestItems.json)
  and [Workshop procedure](2026-12-13-phase-10-signals.md#workshop-access).
  Confirm staged files and targets with Hendrik before uploading.
  During Task 3a Hendrik confirmed that these development items can
  keep the tested packages. Record the current versions and hashes.
  Restore the original server configuration and leave both servers
  stopped. No new Workshop items, changes to reference add-ons or
  personal saves.
