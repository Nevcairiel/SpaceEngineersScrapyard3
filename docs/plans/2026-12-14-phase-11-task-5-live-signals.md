# Phase 11 Task 5 — Switch signals during play

**Reviewed by Fable 5.2 and approved by Hendrik, 2026-12-14.** Base `620596d`. Read the
[phase contract](2026-12-14-phase-11-authoring-and-settings.md#task-5--switch-signals-during-play),
[handoff](2026-12-15-phase-11-handoff.md#working-agreement),
[settings results](../Scrapyard-Implementation-Notes.md#phase-11-task-4-chat-settings)
and [signal protocol](../Scrapyard-Implementation-Notes.md#phase-10-task-5--registration-and-delivery-checks).
Core paths below start in `mods/ScrapyardCore/Data/Scripts/Scrapyard`.

## Player contract

An admin can enable markers with `/sy settings Signals.Enabled true`,
disable with `false` and restore the built-in off state with
`/sy settings reset Signals.Enabled`. The usual key query reports the
saved source and live state. Confirm a change privately under `SY`.
No reconnect, re-equip, character spawn or camera is needed to receive
the switch. The server sends it in the committing update. Each client
clears on receipt. Network delay and retries can delay receipt.

Hendrik wants registration acknowledged in both states. The server
continues shared body discovery even with both switches off. While off,
send only registration and switch control traffic. No marker selection,
encoding, sets, empty clears or marker refreshes. Do not query players
for an empty table just to maintain registrations.

Use one production core with the default off throughout. Retain the
existing 120-tick sampling, 1800-tick live refresh, death clear,
respawn refresh, body-based discovery and delivery, camera-based
display and edge arrows. No new commands, channel, player permissions,
content or table migrations. `Logging.Debug` stays read-only until Task 6.

## 1. Commit the setting before changing the session

- Set `ChatWritable` for `Signals.Enabled` in `Engine/Settings/SettingsCatalogue.cs`.
  Reuse the catalogue, generated XML guidance, parser, permission check
  before decode, private ticketed replies and `SettingsStore` unchanged.
  Update the Task 4 read-only tests and move the guarded refusal in
  `commands-spawn` to `Logging.Debug`. Leave existing files' comments intact.
- Supply `SettingsService` a session operation that can find the live
  signal server after `StartSignals`. The service is created earlier.
  Keep game calls out of the engine. Let the server own the transition
  on its shared `Active.Signals` instance. Compare with the running switch,
  never a mutable alias of the saved resolution. Keep the four tuning
  fields on their existing next-scan path.
- On a verified save or reset, including a verified no-op, reconcile
  the switch with the saved value inside the existing edit guard.
  A transition changes state and invalidates delivery before calling
  any supplied send. Do not wait for client confirmations to answer
  the admin. Report server state, never claim all players received it.
  A repeated value or source-only change has no network or pulse effect.
  Rejection, failed persistence or an unresolved write cannot change
  runtime state. A committed edit with a cleanup warning still applies.
- If the link failed to start, keep the verified startup choice, report
  the unavailable service and next-load value on edits and reads, and
  leave discovery running. Do not create another link. Distinguish
  delayed handler installation from failure to construct the link.
  Check the running value after a callback failure. Retrying an identical
  command must reconcile a mismatch. A broken recipient cannot abort
  delivery to others or undo an accepted write.

## 2. Version the signal wire

Keep reliable secure channel 21338. Reuse the installed transport in
`Game/Signals/GameSignalTransport.cs` and the role checks in
`Engine/Signals/SignalLink.cs`. The installed game path in
`MyModAPIHelper.MyMultiplayer` can dispatch a host request inside the
send. A reliable return value does not prove delivery. Continue waiting
for a nonzero local human on a host. Never create a dedicated client.
Use the direct local reply path. Server-bound traffic requires a nonzero
remote sender with `fromServer=false` or the matching local human with
`fromServer=true`. Remote clients accept only server replies for their
own connection GUID. Keep the Phase 10 trust model.

In `SignalWire.cs` retain the 22-byte prefix, magic `SYSG`, kind at
offset 5 and nonempty GUID at 6. Set byte 4 to **2**. All numbers remain
little-endian. Reject v1 and unknown versions without changing state
or replying. A mixed installation gets no signal display. Do not
downgrade or treat incompatible bytes as an off acknowledgement.
Keep rejection counters and log a version mismatch at most once per
session without identities or packet contents. Command channel 21337
and save formats are independent.

| Kind | Direction | Bytes following prefix | Total bytes |
| --- | --- | --- | --- |
| 1 Register | Client to server | None | 22 |
| 2 State, also the registration reply | Server to client | Positive Int64 revision, enabled byte 0 or 1 | 31 |
| 3 Part | Server to client | Revision, positive Int64 set sequence, existing part fields and payload | 48 header, 64 with part-zero settings |
| 4 Unavailable | Server to client | Revision and positive Int64 sequence | 38 |
| 5 Confirm | Client to server | Positive Int64 revision | 30 |

Use named offsets for part index 38, count 40, total 42, records here
46 and display 48. First label bytes in part zero begin at 100.
Keep 4096 bytes per packet and 64 parts, strict UTF-8, whole records,
greedy packing and the existing duplicate, malformed and overflow rules.
4032 and 4048 bytes remain for records. Respect the different limits
on part zero and subsequent parts, including declared totals before
allocation. Fill part zero with forty 99-byte records plus one of 72
bytes. Fill the next part with forty 99-byte records plus one of 88
bytes. For each boundary, adding one byte must move the last record
into another part. Reject an otherwise valid 4097-byte packet.
Recompute the exact cases in `SignalWireTests`.

| Label bytes | Record bytes | First part | Later part | 64 parts |
| --- | --- | --- | --- | --- |
| 64 | 100 | 40 | 40 | 2560 |
| 7 (Salvage) | 43 | 93 | 94 | 6015 |
| 1 | 37 | 108 | 109 | 6975 |

## 3. Registration, retries and reconnects

**Hendrik's decision.** Renew registration every 1800 simulation ticks
(30 seconds at 60 ticks/s), even while signals are off. A normal
renewal exchanges 83 payload bytes per remote player, excluding game
framing. Register uses 22 bytes, State 31 and Confirm 30. These messages
carry no markers. Renewal leaves the current pulse and delivery sequence
intact and lets a client recover a lost registration without reconnecting.
Task 1 tried the same interval with the authoring probe.

- Tick server control separately from `SignalScan` in `SignalLink.Update`
  on both dedicated and host sessions. Once listening, tick the server
  before either early return for a missing client or a host still
  waiting for a local human. Tick the client once ready.
  First register at offsets 0, 120, 360, 840 and 1800 until a State
  arrives. Thereafter renew every 1800 ticks, including a slow retry
  at that interval if no valid State has arrived. Use one GUID for the
  connection. No more than one scheduled request per update.
- Track at most 256 sender IDs, one current registration and at most
  one unconfirmed replacement per ID. An initial Register creates
  a candidate and immediately receives State. A matching Confirm
  promotes it. Wait for this round trip before the first marker set.
  A different GUID for the same sender gets a fresh challenge without
  evicting the current client. Replace only the candidate on further
  different GUIDs. A stale Register alone cannot reclaim a connection.
  A valid new confirmation replaces the old peer, cancels its batch
  and starts with no inherited roster, delivery or retry state.
- Allocate strictly increasing positive Int64 revisions from a server
  session counter for each new candidate and each real switch. A
  switch can use one new revision for all current peers and candidates.
  Never reuse a revision on re-registration, even with the same GUID.
  Duplicate Register for an existing GUID replies with its current
  State and preserves sequence, delivery baseline and confirmation.
  Confirm is accepted only for the matching sender, GUID and revision.
  It never creates a peer, sends a response or confirms a marker set.
- On a switch mark the current revision unconfirmed and send State to
  every live registration and candidate on that update, including
  players without bodies. Retry every unconfirmed State, including
  the initial reply to a new or replacement candidate. Use delays of
  120, 240, 480 and 960 server ticks, then 1800 ticks between retries.
  A lost first Confirm must trigger the first retry at 120 ticks.
  Only the latest revision can be retried. Duplicate State prompts
  another Confirm.
  Failed, throwing or silently lost sends use the same retry schedule.
  Update deadlines and identities before calls so a synchronous Confirm
  wins. Accept at most one Register per authenticated sender per server
  tick, across all GUIDs. Ignore further requests before allocating
  a revision, replacing a candidate or replying. Never suppress a
  Confirm, scheduled retry or real switch under that limit. Avoid work
  proportional to elapsed time after a pause.
- The two simulation clocks can run at different speeds. If a
  confirmed peer has been silent for 3600 server ticks, resend its
  current State once before expiry. A slow client can confirm that
  message immediately without waiting for its own renewal tick.
  Keep the revision, sequence, delivery baseline and pulse unchanged.
  Send at most one such check per silence period. An unconfirmed
  State already has retries. The healthy 83-byte calculation assumes
  the usual renewal arrives before this extra check.
- Expire a record after 5400 server ticks without a matching Register
  or valid Confirm. Server sends never extend it. Expire candidates
  independently. Reclaim expired slots before refusing new IDs, never
  evict a healthy confirmed client for an unknown sender. Rate-limit
  capacity warnings. Retry registration after capacity clears.
  A client that previously received State but hears no valid State
  for 5400 client ticks clears its display, retires the GUID and begins
  again with a fresh one. Late traffic cannot resurrect that session.
  Expiry after actual silence can cost the current display and start a
  new pulse on recovery. Paused simulation time does not count.
  Unload retires all state.
- No roster omission removes registration. A failed sample changes
  nothing. A missing ID on a successful sample receives no set and
  needs a fresh baseline on its next valid live sample. A listed
  human without a live body still follows death/respawn rules.
  On disconnect a confirmed record can remain for up to 90 simulation
  seconds. Do not allocate a marker cache for a waiting or disabled peer.
  Keep Task 6's future admin notice tied to a confirmed connection,
  never each renewal.

## 4. Invalidate old delivery and start a fresh pulse

1. Keep control state separate from per-revision delivery in
   `SignalServer`. On either switch discard baselines, retry flags,
   cached markers and overflow state. On disable stop immediately.
   On enable the next successful sample sends each established live
   recipient its first complete set even if empty, or Unavailable
   on overflow. A new join starts at the next successful sample after
   promotion. A player waiting to spawn receives the first set after
   getting a body. Do not trigger an extra scan on a switch.
2. In `SignalScan.Update` only enabled delivery with established peers
   can force a roster query on an empty table. Keep discovery before
   selection whenever the table is nonempty. While off skip all
   delivery work, including death clears and refreshes.
3. Snapshot recipients separately for control and sample sends.
   Recheck current peer, revision, enabled state and unload before
   each part and before publishing the delivery baseline. Never iterate
   a dictionary across a transport call. A synchronous reconnect or
   switch during packet zero must stop the old batch. A nested switch
   supersedes all remaining sends for the old revision.
4. Only a well-formed State establishes the client switch. A newer
   revision clears the sequence floor, partial assembly, overflow,
   display and markers before confirming, even if an intermediate
   off message was lost. Same revision and bit confirms again with
   no reset. Reject conflicting bits, older revisions, bad direction
   and foreign GUIDs. Parts and Unavailable require exactly the current
   enabled revision. Validate before advancing any floor. Sequence
   starts at one per revision. Retain the high-water mark on expiry,
   application, rejection of a conflicting duplicate and overflow.
   Preserve the 600-tick assembly expiry and atomic set replacement.
5. For an established peer do not gate the first enabled sample on
   the new Confirm. A set can outrun State and be discarded. If data
   went out before confirmation, force a fresh sequence at the next
   successful live sample after the first matching Confirm. Duplicate
   confirmations never force a refresh. Preserve this guarantee even
   if confirmation arrives during a multi-part send. Normal lost sets
   still recover via the existing 1800-tick refresh.
6. Connect the accepted revision to `SignalHud` and `SignalView`.
   Reset pulse origin and caption cache on a new enabled revision,
   even if no Draw happened while off. The session already skips
   drawing while disabled. On a fresh enable defer the origin until
   a visible HUD, live body, valid camera and a projectable in-range
   marker allow a dot or edge arrow. The first draw starts at offset
   zero. Empty, out-of-range and overflow sets cannot consume that
   opportunity. Keep the same origin for updates, timer/range edits,
   renewal, respawn and ordinary empty-to-nonempty transitions within
   a revision. Use the same first-draw rule for an enabled join.
   This changes the initial hidden-HUD case in
   `HudModesDoNotResetTheClock`. Start that test with a visible frame
   to pin the existing running-clock rule, and separately test an
   initial hidden frame followed by a first visible frame at tick 180.

## 5. Automated checks

- Update affected unit tests in `projects/ScrapyardUnitTests`, including
  existing byte fixtures, multipart limits, registration counts, retry
  timing, early packets, reconnects and empty-table assertions. Retain
  all unrelated Phase 10 protections. Exercise mixed versions both
  ways, bad sizes and fields, stale Confirm and State, wrong senders,
  duplicate multipart records, overflow at one past each capacity,
  recovery, late replies after unload and exact UTF-8 boundaries.
- Drive the actual link, scan and server with supplied transports and
  independent client clocks. Use two simultaneous clients, a host
  using the synchronous request path and a dedicated role. Cover
  off join, enable, disable mid-pulse, rapid off/on with an omitted
  intermediate State, disable and re-enable while dead, respawn,
  empty sets and visits while both switches are off. Lose, delay and
  reorder registration, State, Confirm and parts independently. Lose
  the first Confirm and require promotion on retry. Flood one sender
  with distinct GUIDs in a single tick and verify one reply and one
  candidate while another sender succeeds. Tick the server with no
  local human and no client. Run at server/client tick ratios of 4:1
  and 1:4 for several renewal periods. With working transport require
  a stable revision and pulse. Drop the extra check and all other
  traffic to exercise expiry and recovery with a fresh registration.
  Test exceptions, duplicate renewals, long silence, fresh GUIDs,
  capacity and expiry boundaries. Omit a player after several applied sets,
  then prove delivery recovers. Switch, replace either recipient or
  unload from inside a send. Ensure no stale part or baseline survives.
- Use the Task 4 settings disk and real control path for true, false,
  reset, source-only changes, external edits, invalid XML and pairs,
  backup, pending, verification and cleanup failures, unavailable
  service and retry. Verify timing, no I/O on reads, active/saved
  separation, temporary director independence and no spurious sends.
  Assert 31 chat-writable keys and only `Logging.Debug` deferred.
- Measure disabled idle cost in a scratch net48 harness. Compare 0,
  1, 16 and 256 confirmed peers over at least 36000 updates after
  warm-up. Record ticks, elapsed time, requests, replies and bytes
  separately from marker selections, batches and player queries.
  Include an empty table and a second nonempty discovery control.
  Require zero marker work and zero empty-table queries while off.
  Report the measurements as local evidence, without extrapolating
  them to live server load.
- Extend existing Torch cases. `signal-exchange` drives v2 with
  supplied operations, switch retries, split data and clears.
  `signal-session` still checks the real dedicated sender-zero rejection
  on 21338 and the one refusal on 21337, without elevating sender zero.
  Keep `settings-first`'s pristine-template checks first. Exercise
  true, false, true and reset against the real session's command server,
  checking the running server switch and exact final template before
  the existing edits. Keep the Task 4 two-start expectations intact.
  Use the guarded second server for denial of an actual signal edit
  in `commands-spawn`. No later writes to the main settings file.
- Run `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590` on
  `SY-Torch-DevServer` only. Baseline 3224 unit tests, 41 Torch cases
  (35 + 6), 159 core files. Require a clean build and both starts.
  Keep the tree unchanged during each run. Retain output, actual run
  ID and report, timestamped Keen excerpts, XML snapshots, package
  manifests and hashes under `SY-Phase11-Work\Task5`. Register any new
  Torch case in both lists. Rerun after changes to tested code.

## 6. Stock client with Hendrik

1. Follow the [Workshop procedure](2026-12-13-phase-10-signals.md#workshop-access)
   and [handoff](2026-12-15-phase-11-handoff.md#evidence-and-player-testing).
   After automated checks stage one clean core from the tested tree.
   Present the manifest and target for separate approval before updating
   Unlisted core **3856055120**. Verify visibility, ownership, downloads
   and actual game versions. Keep example **3856055153** and probe
   **3855806580** unchanged. The test core may stay updated. No public
   release, push or approval inferred for a later changed upload.
2. Use fresh disposable Earth copies with distinct session names and
   stock local mods for single player, matching the staged files.
   For the remote run use the loopback player server at
   `127.0.0.1:27017` without the test plugin. Never run both servers
   at once. Preserve and restore the player configuration, keep admin
   IDs and secrets out of evidence and use one short player step at a
   time. Use a completed save while connected before restart. For
   single player save explicitly under the same name. Avoid Save As.
3. Repeat the following on each path. Start with no settings file,
   confirm default-off registration, and run `/sy director off` at
   EarthEasyStation. Record any automatic cluster separately. Place
   two distant Farms with the [Phase 10 sites](2026-12-13-phase-10-signals.md)
   using `/sy theme Farm seed <seed> at <x> <y> <z>`.

   | Farm | Seed | Site |
   | --- | --- | --- |
   | B | 1107080205 | `51671.0078125 -30014.6640625 11487.83203125` |
   | C | 1563990494 | `54843.38671875 -24833.794921875 9261.8876953125` |

   Confirm IDs and centres from the save, sufficient separation,
   both live and undiscovered, inside camera range and outside
   discovery reach. Use alternate sites if terrain or interference
   requires it. Confirm no signals before the switch.
4. Without reconnecting set true. Verify both markers and a fresh
   pulse. Type `/sy settings Signals.Enabled false` in advance, then
   submit during a visible pulse and check immediate clearing.
   If chat timing misses the window, repeat. While off,
   approach B on foot inside its discovery radius for several samples,
   remaining clear of C. Return beyond B's reach. Verify the table
   still has both live, B discovered and C undiscovered. Re-enable.
   Only C of that pair should return. Confirm the saved true override
   and reload the same world using identical core files. Check C
   returns without a command. Reset, check off and the absence of an
   active XML override. Leave disposable worlds off.
5. Record player observations separately from logs, including skipped
   checks. Log only bounded transition, confirmation and first-set
   evidence with revision and counts, never IDs or GUIDs. Verify
   registration, renewed state, discovery flags and XML with filtered
   logs and snapshots. No new test command. Loopback does not establish
   resilience to lost or reordered packets. Identify these as simulated
   checks. Keep live two-player, remote-on-host and EOS gaps explicit.
   Task 16 still covers real non-admin denial.

## Delivery

Obtain Fable 5.2 plan review and Hendrik's approval before committing
the plan locally on `master`. Implement, verify both stock paths and
update design §§8a and 9, implementation notes, roadmap, phase plan
and handoff. Get an independent result review, address findings and
obtain approval for separate local code/test and documentation commits.
