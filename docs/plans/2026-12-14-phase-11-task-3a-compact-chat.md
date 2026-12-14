# Phase 11 Task 3a — Compact command chat

**Workshop decision during testing, 2026-12-14.** Hendrik approved
the staged core update and confirmed the test items can stay at their
latest tested versions. This supersedes package restoration in stock
steps 2 and 5. Restore the original player server configuration.

**Approved for implementation, 2026-12-14.** Base `9eda42b`. Fable
5.2 cleared the revised plan. Hendrik asked to proceed with concise replies,
headings only for multiline answers and no duplicate confirmations.
Follow the [phase plan](2026-12-14-phase-11-authoring-and-settings.md#task-3a--compact-chat-for-existing-and-new-commands)
and the [working agreement](2026-12-14-phase-10-handoff.md#working-agreement).

## Player contract

- A player typing `/sy`, a valid command or a malformed Scrapyard
  command sees no local echo. Preserve the existing case-insensitive
  whole-word rule, including surrounding whitespace. Ordinary text,
  other commands and `/system` pass through with their original
  `sendToOthers` value. Keep the game's input history.
- Use `SY` as the author of every core chat item. The game supplies
  the separator and optionally the time. Never change preferences.
  Keep the command prefix, syntax, log identifiers, permissions and
  destinations. Leave the probes alone.
- Keep a single-line reply on one line. No heading or extra LF.
  For multiline answers, put a short heading or useful summary beside
  `SY` and the optional time. Start each detail at the left margin on
  a new line. Reuse an existing summary to save a row. Omit filler,
  repeated labels, blank spacers and decorative dividers. Keep names,
  identifiers, units, seeds, exact coordinates, warnings and remedies.
- Give the outcome once. If a single line answers the command, stop
  there. For errors, name the problem and a useful correction. Avoid
  generic success lines and repeated help prompts. Keep details in
  the log when they do not help the player act. Preserve the exact
  permission refusal and the information needed to repeat a spawn.
- A spawn reports its seed and position before planning starts.
  On full success report the count and cluster ID once. On partial
  success lead with the actual and planned counts, then give any
  omitted count and the first failure. A rejection is a single answer.
  If all planned pieces spawn but some were omitted during planning,
  add the omitted count on a second row. With no additions use
  `Spawned 0 of 3 pieces` (or `Spawned 0 pieces` for an empty plan)
  without a cluster ID.
- No new commands, content changes, settings edits, clipboard writes,
  public broadcasts or HUD replacement. Task 3b owns command metadata
  and generated help. Apply the same layout to later commands.

Examples with the game's `SY: ` prefix and timestamps off.

```text
SY: Cluster #7 spawned (2 pieces)
```

```text
SY: Cluster #7 spawned (2 of 3 pieces)
Shed failed to spawn. No room.
```

For help, aim for a short reference that fits in one chat item.
The following illustrates the current forms. Keep the syntax and the
default placement rules clear. Task 3b will generate the same style
from command metadata.

```text
SY: Commands
/sy theme <id> [seed <n>] [here | at <place>]
/sy structure <id> [seed <n>] [here | at <place>]
/sy repeat <cluster id> [here | at <place>]
/sy clusters [within <metres>] (default 10000 m)
/sy director [on | off] (until restart)
Spawn ahead. Repeat at original site unless overridden.
Quote IDs with spaces. Use Mod/Id for duplicates.
Place = x y z or pasted GPS.
```

### Transient feedback

The [MES chat handler](../../Reference%20Addons/MES/Data/Scripts/ModularEncountersSystems/Sync/ChatManager.cs#L215)
uses `MyVisualScriptLogicProvider.ShowNotification` with the player's
identity, 5000 ms and white text. The installed game's default
notification position is (0.5, 0.66), horizontally centered below the
crosshair. Minimal HUD can suppress it. This is a source reading.

**Proposal for later tasks.** Use a local
`MyAPIGateway.Utilities.ShowNotification` on the requesting client for
disposable feedback such as a clipboard handoff (Task 6). Use a short
white line for five seconds, once. Tool and mode changes update the
[persistent tool HUD](2026-12-14-phase-11-authoring-and-settings.md#task-12--equip-the-sy-authoring-tool)
in place using Task 12's required Text HUD API dependency. Do not
repeat mode changes in chat or notifications. Check normal and minimal
HUD during the relevant task. Use private chat for errors, refusals, warnings, saved
changes and facts a player may need to recover. Never infer the
destination from the text or the most recent command. Keep Task 3a's
existing server replies on the ticketed chat path.

## What the installed game does

Read in game 01_211_019. Excerpts are under
`SY-Phase11-Work\Task3a\types` outside the repository. See the
[command notes](../Scrapyard-Implementation-Notes.md#admin-commands-design-9).

- `MyGuiScreenChat.OnInputFieldActivated` records history and handles
  built-in commands first. For other nonblank input it calls
  `MyAPIUtilities.EnterMessage` and only sends the line if
  `sendToOthers` remains true. The visible `> /sy ...` echo comes from
  `CommandClient.Entered`. Removing that call leaves the game in
  charge of ordinary chat.
- `IMyUtilities.ShowMessage` adds a local `MyHudChat` item.
  `MyHudControlChat` consults `ShowChatTimestamp`, adds the author
  and separator once per item, then appends the body.
  `MyRichLabel.Append` splits embedded LF and CRLF. Wrapping can
  still use several display rows. The game's `/timestamp on` and
  `/timestamp off` save the player's global choice. The mod will
  never invoke them. Check the actual rendering with a stock client.

## Implementation

### 1. Group one answer at a time

Add a small pure operation beside `Engine/Commands/CommandWire.cs`
that accepts ordered logical lines and emits complete message bodies
to a supplied action. Use one local buffer per call. Call it explicitly
where a list of related lines is produced. No timers, state shared
across replies or grouping by ticket. The client uses one ticket per
session, including while earlier jobs are still in flight.

- Keep channel 21337, reliable targeted delivery and the current
  packet format. A normal ticket is 16 ASCII bytes plus one LF.
  `MostBytes` is 2000, leaving `MostLineBytes` = 1983 for the body.
  This limit applies equally to local host and remote replies.
  Preserve `TryUnpack` splitting only at the first LF, supported short
  test tickets and existing ticket checks. Do not spend extra space
  when a ticket is short. The 2000-byte guarantee is for the game's
  normal client ticket and shorter ones. An arbitrary longer ticket
  from a custom sender is outside that guarantee, as today.
- Count the heading and every LF in the UTF-8 budget. A heading
  supplied just for layout must fit with at least one detail. If it
  cannot fit, omit that heading and preserve the detail. A summary
  carrying actual information must always be delivered once. For a
  continuation, pack the details first. Add the topic heading
  (`Commands`, `Clusters`, `Director` or `Spawn`)
  only if multiple rows fit and the heading displaces none of them.
  Never repeat a summary, create a decorative heading-only packet
  or add a heading to a single remaining line.
- Measure in UTF-8. Fit a single overlong logical line to the full
  body limit with `CommandWire.Fit`, preserving its ellipsis and
  surrogate-pair rule. Never shorten a line to fill the previous
  message. Append the next fitted line with a single LF only if the
  body including that separator fits. Exact fit stays together.
  Otherwise emit the current body and start the next with that line.
  Finish by emitting the remaining body. No added trailing separator.
  Count logical lines even when empty. An empty collection emits
  nothing. Suppress an empty body on its own to avoid a bare `SY`
  label. Preserve blank lines inside a batch and keep any line breaks
  inside a supplied value as data.
- Preserve producer-specific limits, including
  `DirectorStatus`'s 1900-byte limit for status rows, list limits,
  totals and the parser's bounded quotation of bad input. Update
  comments that equate a logical line to a complete packet.

### 2. Integrate with the command server

`Game/Commands/CommandServer.Run` and `Receive` deliver one callback
per **message**. Keep the per-message fitting guard for single
answers. Use the same grouping operation for these four producers.

| Producer | Batch boundary |
| --- | --- |
| Help, including bare `/sy` | Use `Commands` as the heading. Shorten the six existing help lines in `AdminCommands.Help` (993 UTF-8 bytes today). Give each form its own line. State shared ID and place rules once. Preserve all options, default range and temporary switch semantics. |
| `Clusters` | Move the totals from `ClusterList.Lines` or `Unplaced` to the first row as the summary. Include the range when applicable. Put each cluster on a separate row starting with `#<id>`. Keep nearest-first order where distances exist. Put omitted counts and warnings on their own lines. Totals alone stay one line. |
| `DirectorCommand` | Use the shortened `DirectorStatus.Header` as the summary. Keep jobs, players and themes underneath. Combine empty sections into one short line. A switch command returns just the short state. |
| `Ended` | Format one completion for theme, structure and repeat inside the existing callback guard. Full success needs one line. Use the result as the heading when omissions or failures need more lines. Include the cluster ID only when at least one piece was added. Keep the first failure reason and distinguish pieces left out of the plan from failed spawns. |

Leave progress at its current call site before `PlanAndSpawn`.
A queueing error after progress is a separate immediate message.
Never hold a callback open to collect future lines. Preserve existing
exception guards, sender and ticket captures, including when a second
command runs before the first completes.

Keep the admin check before decoding. A non-admin still receives
exactly `CommandServer.AdminsOnly` once per sender per server session,
without a ticket. Never group it. Keep the engine-not-running reply
and the server's sender-zero handling. `ScrapyardSession.Reply` still
shows one body directly on the host or packs one body for that
recipient. No network round trip to the host itself.

**Hendrik's decision.** Show the first refusal once per sender per
server session. Later denied attempts stay silent. Never replay a
cached refusal. Forward every command privately so the server checks
current permissions even after a refusal. If the engine failed to
start, non-admins continue to receive no answer.

### 3. Client input and display

In `Game/Commands/CommandClient.cs`, remove the explicit echo and
set the single chat author to `SY`. Keep subscription, unsubscribe,
exception handling, local display and transport in the game layer.
Keep the parser's existing distinction between unrelated text and a
malformed command. Suppress forwarding before sending, even if the
send throws. Send the original text to the server unchanged.

Keep input and response decisions testable without game state. Move
the existing ticket, pending-answer flag and decision logic into a
small pure helper under `Engine/Commands` with supplied send and
display operations. Keep a single instance per client. The pending
flag is set before sending, including for synchronous replies.
The session still requires `fromServer` for remote responses. Accept
repeated matching-ticket replies, including late completions. Accept
the exact unticketed refusal only while awaiting an answer. Wrong
tickets, a refusal with extra lines and invalid packets neither display
nor clear a pending request. Never split the body again for display.
Keep the current host path and do not add a per-command ticket scheme.

If sending returns false or throws before an answer arrives, show one
local `SY` message saying `Could not send command.` Keep the input
suppressed, log the failure and never resend automatically. Preserve
the previous pending flag so a failed attempt cannot authorize a
refusal or cancel one owed to an earlier command. A synchronous
answer, including direct host display, clears the flag and takes
precedence over a subsequent failure from that send. Keep failure
display separate from accepting an answer. Reliable sends in this
build normally return true after raising the event. Silence alone
cannot establish failure and triggers no timeout message.

## Verification

### Unit tests and Torch

- Add cases under `projects/ScrapyardUnitTests/Commands` for zero,
  one and many lines, blank lines, exact 1983 bytes, a separator
  causing overflow, a legal long line after a short one, and an
  individually oversized line followed by another line. Cover ASCII,
  accented text, a three-byte character and a surrogate pair at the
  cut. Check exact bodies, order, no missing or duplicated lines,
  independent and re-entrant calls. Pack each with a normal ticket,
  assert at most 2000 bytes and unpack it back to the same body.
- Test short headings, reused summaries, continuation headings and
  a full-size detail that must fit alone. Assert no added heading on
  single replies, no duplicated totals and no blank spacer rows.
  Update the help, cluster list, director status and spawn reply tests
  for the new copy and order. Require the current help to fit in one
  message under half its old 993 UTF-8 bytes, including the heading
  and separators. This is a regression check for the current command
  set, not a wire limit. Keep coverage of every argument, state,
  count and warning. Check that full success gives one result line
  and partial success never repeats the planned count in another row.
- Exercise the pure client path with a recording transport and display.
  Include ordinary chat, an already suppressed line, a prefix collision,
  mixed case, bare help, syntax errors and a synchronous reply.
  Test false and throwing sends with and without a previous pending
  request, and failure after synchronous display. Check the exact
  local error, no echo, one send when appropriate, author and complete
  multiline body, ticket reuse, wrong tickets, oversize packets,
  unsolicited and repeated refusals, a refusal with an extra LF and
  delayed ticketed replies after the pending flag clears.
- Adapt `ScrapyardTests/Tests/Cases/CommandsTest.cs` to capture
  message boundaries as well as logical lines. Update expected text,
  header counts, summary positions and cluster ID lookups. Keep the
  timing and content assertions. Update the wait loop and `LootFilledTest.ListLine`
  so a grouped completion or a cluster in the middle of a message
  cannot cause a timeout or disappear from a lookup.
- In `commands-spawn`, also assert **raw callback counts and bodies**
  for help, the idle director, a short cluster listing and an actual
  successful spawn. Check progress before any runner update, then one
  single-line completion on full success. Exercise a second command
  between progress and completion and verify which callback and
  ticket each response uses. Keep rejection, long-id, late-failure,
  admin and refusal cases. Exercise `Receive` through pack/unpack with
  the normal ticket as well as the existing short-ticket checks.
  Replace the six-callback help and per-line director assertions in
  `CommandsTest.cs` (base lines 697–719) with checks of grouped bodies
  and every returned ticket. Check an exact 1983-byte body through
  `Run` so its outer guard cannot shorten it.
  For one sender, assert that the first denied request receives the
  exact unticketed refusal, the second receives nothing, and a help
  request immediately after promotion receives the ticketed answer
  without reconnecting. Keep `signal-session`'s real channel and
  sender-zero refusal checks.
- Run `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590`
  against the offline dev server. Baseline is 3058 unit tests and 41
  Torch cases (35 + 6). Extend existing game cases. If a separate case
  is needed, register it in both lists. Require a clean build and both
  starts passing. Keep the output, result with its run id, matching
  Keen excerpts and test times in `SY-Phase11-Work\Task3a`. Leave
  source files unchanged throughout the run.

### Stock-client acceptance

Use the same tested core on both paths. No second account required.
Keep the dev server and player server separate and stopped between runs.

1. Prepare a disposable offline Earth world for the local host with
   uniquely named local copies of the core and example. Verify the
   loaded packages. Use new session names and storage, default signals
   off and no personal saves. Never replace a pre-existing world.
2. For the remote path follow the [Workshop procedure](2026-12-13-phase-10-signals.md#workshop-access)
   and [test registry](../../tools/WorkshopTestItems.json). Before any
   upload verify the previous package and its restoration source,
   app, owner, item and visibility. Present the staged runtime files,
   hashes, target and restoration to Hendrik for explicit confirmation.
   Temporarily update only Unlisted test core `3856055120`. Keep the
   existing example `3856055153` and probe `3855806580` unchanged.
   Use a disposable loopback Earth save on `SY-Torch-Player` with
   Hendrik as admin. Check server and client downloads against the
   manifests. Keep credentials, ids of players and private configs
   out of uploads, evidence and the repository.
3. On both paths, ask Hendrik to note his original timestamp setting.
   With timestamps on and off, try ordinary chat, `/sy help`, a
   malformed command such as `/sy director maybe`, and `/sy director`.
   Confirm ordinary chat behaves normally, both command forms have
   no visible input echo and the response has one `SY` and one or
   zero timestamps per message as appropriate. Check multiline help
   and status with chat open and closed. Confirm only the short heading
   or summary shares the sender's row. Check full-width detail rows,
   wrapping, scrolling and single-line answers without a heading. Restore
   the original timestamp setting manually. Built-in timestamp command
   echoes belong to the game.

   For the remote check bracket valid and malformed `/sy` commands
   with two distinctive ordinary global-chat lines. Check only the
   current run in `SY-Torch-Player\Logs\Chat.log` or the `Chat`
   logger in the dated Torch log. The installed `ChatManagerServer`
   logs unconsumed chat there. Require both ordinary lines and no
   Scrapyard command or response between them. The separate Keen
   command audit is expected to contain valid commands. Retain only
   the sanitized result. If the controls are absent, repeat with
   global chat selected or record the check as unverified. An empty
   log proves nothing.

4. On each path stop automatic placement with `/sy director off`.
   In a fresh copy of the Earth world use the Phase 10 Farm command
   `/sy theme Farm seed 1107080205 at 51671.0078125 -30014.6640625 11487.83203125`.
   Check `/sy clusters` from EarthEasyStation with the live cluster.
   Check the seed/site appears before the concise completion.
   Check for redundant confirmations and unnecessary wrapping. Note
   any rejection, skipped check or display
   issue. Record the player's observations separately from logs.
   Automated routing checks cover recipient isolation. Do not claim
   a simultaneous second-player observation.
5. After disconnect stop the player server, restore the approved
   previous core package and original server configuration, verify
   hashes and Unlisted visibility and leave both servers stopped.
   Record the last verified client cache separately. If a stock-client
   check or upload is unavailable, state the gap and retain the other
   evidence. Do not count unobserved checks as passes.

**Done when** automated tests establish grouping, message limits,
delayed delivery and ticket handling, and host and remote checks
confirm compact private chat in both timestamp modes. Record any
remaining gap for Hendrik before closing the task.

## Delivery

Obtain Fable 5.2's independent plan review and Hendrik's approval.
Commit the reviewed plan on `master` before implementation. Update
design §9, implementation notes, roadmap, phase plan and handoff.
Check LF and `git diff --check`. Supply the implementation, tests and
evidence for independent result review. Address findings, rerun affected
checks and obtain approval before separate local code/test and
documentation commits. No push. Next is Task 3b.
