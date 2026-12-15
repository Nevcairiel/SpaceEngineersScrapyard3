# Phase 11 Task 3b — Command metadata and generated help

**Approved by Hendrik, 2026-12-14.** Base `efd148c`. Fable 5.2 found
no blockers. This revision incorporates the review clarifications.
Follow the
[phase plan](2026-12-14-phase-11-authoring-and-settings.md#task-3b--command-metadata)
and [working agreement](2026-12-15-phase-11-handoff.md#working-agreement).
Read the [Task 3a results](../Scrapyard-Implementation-Notes.md#phase-11-task-3a-compact-chat)
for the private chat behaviour and stock-client evidence.

## Contract

Define the six existing commands in code once. The parser uses the
catalogue to identify commands and allowed forms. Help renders from
the same facts. Phase 13 can read the structured descriptions and
examples without parsing display text or starting the game.

Preserve accepted input, parsed values, error wording and order,
permissions, execution and destinations. Keep the 40 UTF-16 unit
error quotation limit, ticket checks, no echo, first refusal only,
one message per answer where it fits, and immediate spawn progress.
No new command, settings change, clipboard operation or wiki generator.
Task 4 will register settings. Task 6 will add `/sy diagnostics` and
shorten director status then. Until then `/sy director` still reports
all the current sections and the on/off switch remains temporary.

## Player output

Generate the following one private body for both help requests,
including the heading. The game adds the sender and optional time.
Put the two ways to ask for help in the heading to keep nine rows.
Retain the Task 3a size of 372 UTF-8 bytes with eight LF separators
and no trailing newline. Keep the existing 496-byte regression ceiling
for this command set. Future commands may extend it deliberately.
The approved example deliberately changes the Task 3a heading and
shortens two hints. The three hints are shared editorial notes for
placement defaults, content IDs and place input. Emit each once for
the commands using it. Keep `/sy help <word>` invalid.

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

Keep longer descriptions, permissions, constraints and examples
available to the future documentation generator without adding chat
rows. The command synopsis shows canonical option order. Metadata
also records where either order works.

## Catalogue and parser

Paths under `Engine/Commands` refer to the core mod.

1. Add a pure C# 6 catalogue and small definition types beside
   `AdminCommand.cs`. Keep the ordered list private and expose
   read-only iteration and lookup. Avoid exposing mutable arrays or
   per-session state. Use immutable data for command kind, canonical
   name, bare-prefix alias, purpose, admin permission, effects,
   argument definitions, compact notes and examples. Separate the
   read-only director query from its two switch effects. Keep actual
   authorization in `CommandServer.Receive` before decoding.
   Store definitions in diagnostic order (theme, structure, clusters,
   repeat, director, help). Give each a help rank independent of enum
   ordinals. Use a public immutable catalogue with a default instance.
   Allow a supplied catalogue for parsing and rendering in tests.
   Provide a pure `Problems()` check for duplicate or incompatible
   definitions. Run this in tests, never on game startup. The client
   also parses commands in `CommandChat.Entered`.
2. Describe positional arguments and option groups structurally.
   Record literal tokens, names, display placeholders, value types,
   required or optional status, alternatives, allowed order, defaults,
   units and constraints where applicable. Share definitions for
   content IDs, seeds and placement across commands. Represent GPS
   and three coordinates as two ways to supply the same place.
   Keep defaults with their source, including `ClusterList.DefaultWithin`.
   Do not duplicate the synopsis as an independent usage string.
3. Use the catalogue in `AdminCommands.Read` for unquoted,
   ordinal-ignore-case command lookup and bare help. Resolve option
   words through the selected definition. Use the same literal names
   in the GPS tokenizer and in the required-ID checks. Derive the
   unknown-command suggestions from the names in their existing
   diagnostic order. Keep the focused value readers, duplicate and
   conflict checks and the `AdminCommand` result. Retain the current
   unrelated-input versus syntax-error distinction. No general
   grammar engine or parsing examples at game startup.
   Tokenization precedes lookup. The unquoted `at` token and GPS
   rules apply catalogue-wide even for invalid commands. Generate
   the director usage error from its synopsis. Retain the distinct
   explanatory error wording for seed, location and range options
   and the server's `PlaceForms` and `HereHasNone` with regression tests.
4. Generate the heading and ordered rows from the definitions.
   Keep the shared placement and ID hints once. Format numbers with
   invariant culture. Use a single generated representation for
   `Game/Commands/CommandServer.cs` and tests. Replace the old
   `AdminCommands.Help` constant and hard-coded help topic wherever
   used. Continue to call `CommandWire.SendLines` with its topic flag
   and existing 1983-byte budget. Leave `CommandWire`, channel 21337,
   the game client and the other reply producers unchanged.

| Command | Inputs, defaults and effects to capture |
| --- | --- |
| `help` | Bare prefix or explicit help, no arguments. Show the private reference. |
| `theme`, `structure` | Required case-sensitive ID, optionally qualified. Draw a seed unless a signed 32-bit integer is given. Spawn ahead by default. Allow seed and location once each in either order. The structure uses its own slots and mod defaults. |
| `repeat` | Required positive decimal 64-bit live cluster ID. Reuse its theme or structure and seed. Default to the original site. Allow a location override and no seed option. |
| `clusters` | Optional `within` with positive finite metres. Default 10000 m. List nearby live clusters nearest first with totals. Describe the existing no-position behaviour. |
| `director` | No argument reads status. One unquoted `on` or `off` changes the running director until restart. The world file stays unchanged. |

Preserve the current lexical rules. Quoted words do not act as
keywords. Quote IDs with spaces or reserved option names. Preserve
the parser's existing treatment of quoted values. `here` and `at` are
exclusive. Coordinates are three finite invariant numbers. A pasted
`GPS:` keeps its case-sensitive prefix, name up to 32 UTF-16 units,
colon-delimited coordinates, optional suffix and original precision.
Document the whole-word, case-insensitive prefix, quoted values
including GPS, signed seeds including leading plus, exponent support
for ordinary coordinates and the narrower GPS syntax of digits,
decimal point and minus. Use the existing readers as the authority.

## Verification

- Add unit coverage under `projects/ScrapyardUnitTests/Commands`.
  Independently enumerate `CommandKind` and expected supported forms.
  Fail for missing or duplicate kinds, case-insensitive names, bare
  aliases, conflicting option tokens within a form, missing help,
  permission, effects, argument facts or examples. Exercise negative
  fixtures for duplicate and unreachable definitions. Reflection
  belongs only in tests. Require every parser route to use a
  documented definition, and every documented route to parse.
  Expand the actual metadata into inputs for each alternative,
  optional presence and permitted order. Compare them against an
  independent matrix. Reject options on commands that lack them,
  including seed on repeat and within on theme. Tie documented facts
  to tests, including both signed seed limits, zero range, zero and
  signed cluster IDs, and ordinary chat returning false with no error.
- Give each form a real example and assert its parsed kind and every
  argument including nulls and `Here`. Check bare and named help,
  both spawn kinds, read and switch forms, listing with and without
  range, repeat with each placement, quoted IDs and qualified IDs.
  Independently exercise every combination of seed presence and
  default, here, coordinate and GPS placement for both spawn commands,
  including reversed option order. Test mixed case, quoted keywords,
  reserved IDs, duplicated or incompatible options, extra input,
  invalid numbers and malformed GPS. Keep the existing error tests.
  Examples must never execute commands.
- Compare generated help against an independent literal fixture
  in tests. Assert the exact heading, rows, UTF-8 size against the fixture, order,
  shared hints and no truncation under a non-English culture too.
  Adapt `AdminCommandTests`, `CommandBodyTests`, `ClusterListTests` and any other
  references. Exercise the normal ticket through pack/unpack.
  Check that varying representative metadata changes rendered syntax
  and lookup together without changing the production catalogue.
- Extend the existing Torch `commands-spawn` case in
  `mods/ScrapyardTests/Data/Scripts/ScrapyardTests/Tests/Cases/CommandsTest.cs`.
  Check the same single generated message for bare and named help
  through the real command server. Assert the expected heading and
  all forms independently of its renderer. Keep authorization,
  promotion, interleaved tickets and the existing actual spawns.
  No new test case registration or game API is planned.
- Run `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590`
  on the offline dev server. Baseline 3078 unit tests and 41 Torch
  cases (35 + 6). Require a clean build and both starts passing.
  Keep the source unchanged during the run. Retain output, actual
  result file with run id, matching timestamped Keen excerpts and
  rendered help under `SY-Phase11-Work\Task3b`. Check LF and
  `git diff --check`. The rendering and transport path was exercised
  in Task 3a. No player session or Workshop upload is planned for
  this metadata change. Record the revised heading as unobserved
  in a stock client. Record the runtime file count against Task 3a's 154.

## Delivery

Obtain independent Fable 5.2 review and Hendrik's approval before
committing this plan on `master`. Implement, verify and update design
§9, implementation notes, roadmap, phase plan and handoff. Have
Fable review the tested result independently. Address findings,
rerun affected checks and obtain approval before separate local
code/test and documentation commits. No push. Next is Task 4.
