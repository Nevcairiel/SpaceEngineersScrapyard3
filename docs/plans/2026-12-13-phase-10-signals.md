# Phase 10 — Signals

Draft, 2026-12-13. Task 1 is the spike. Write out the later tasks after its
measurements and Hendrik's decisions. No implementation has started.

**Goal.** A player joins a dedicated server, sees a signal at the centre of a
cluster, approaches it and discovers it for everyone. It stays gone through a
reconnect and a save and reload. The same display works in single player and on
a local host. The server decides what exists. The client draws an icon, label
and distance without touching the player's GPS list.

Read the design §4.2, §5.1–2, §8, §8a, §9, §10 and §13a, the implementation notes
under *HUD markers*, *Marker sync*, *Admin commands*, *Persistence* and *Testing
and tooling*, the roadmap's phase 10 points and the phase 9 handoff §3–7.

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

- Keep a standalone `mods/ScrapyardSignalProbe` in the repository with its own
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
Verify visibility and item id after every upload. No upload has been tried.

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
from the probe client, check that it is finite and normalise a nonzero vector
before placing the point 5 km ahead. Hold that world point fixed during
the size and chunk checks. Only the probe accepts this direction. Use
only bounded test requests and fixed responses. Record tick, request,
sequence, sizes, callback order and byte comparison on each side. Never log
the nonce or password. Handle unload and ignore late callbacks.

### Hands-on recipe

Hendrik plays on the stock client. Codex prepares the worlds, runs the server,
reads the logs and records the results. Before upload, try steps 1–4 in a
disposable local world with a standalone copy of the staged probe in the
game's Mods folder. After upload, repeat with the Workshop item on the
dedicated server via Direct Connect to `127.0.0.1:27017`. Record the source
and build tag for each run. Repeat the local pass if the probe changes.

1. Spawn and check the automatic response. In first person, stand still,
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
   set clears the display. On the host, also check synchronous send, receive
   and return order and one display update per complete set.
4. Leave and reload in the same process. Check one fresh handshake and no
   callbacks from the old session. On the dedicated run reconnect without
   restarting the server and check that only the new join label appears.
5. Hendrik reports the visible results by step, with a screenshot of the
   marker in each environment and screenshots for discrepancies.
   Codex matches those observations to the current run in
   `%AppData%\SpaceEngineers\SpaceEngineers_*.log` and the player server's
   `Logs\Keen-*.log`. Record timings, limits and failures in the notes.
   Revise the later tasks from this evidence and submit them for review.

**Exit.** Report rendering, host delivery and dedicated delivery separately. A log
of a draw call alone cannot pass the display check. If drawing proves unusable,
bring the evidence back before continuing with the server model alone (§8a).
There is no GPS fallback.

## Later tasks in outline

The following are proposals for review. The spike settles the transport and
drawing details. Resolve open behaviour with Hendrik one question at a time.

2. **Content.** Replace the ignored `SignalXml` placeholder on `Defaults` and
   `Theme`. Define and validate enabled, label, colour, pulse, visible range,
   discovery range and lifetime. Resolve theme over its mod's defaults over
   built-ins. Start from 10 km visible and discovery following `MinSpawnDistance`
   (2.5 km by default). Decide the remaining defaults, units, bounds, invalid
   content policy and field inheritance before coding. Ask whether a lone
   `/sy structure` should take the anchor mod's signal defaults as it does for
   loot, or stay silent. Recommend the latter because §8a ties the signal to a
   theme. Future lead sites get none.
   Update `KnownNames`, the tests for ignored XML and the complete registry
   fixture. Keep the settings file for phase 11.
3. **Record and migration.** Decide eligibility when the anchor opens the
   record so a mid-spawn save has a definite answer. Propose one active flag,
   lifetime counted from `Spawned` on `ClusterTable.Now`, and no retroactive
   signals for version 1 records. Write `TableText` version 2, read both versions.
   Test real v1 text, v2 round trips, malformed fields, unread preservation and
   save during placement. Rebuild only from surviving live records after load.
   `ClusterEnded` misses ends during load and can fire during tracker unload.
   Specify missing or changed themes on reload and prevent reactivation.
4. **Server lifecycle.** On a separate short interval check every connected
   human with a live character, including stationary, seated and safe-zone
   players, even with the director off. The marker sits at the centre (§8a).
   Discovery uses the nearest edge (§5.2). With a 100 m radius and 2,500 m
   discovery range, test just outside, at and just inside 2,600 m from the
   centre, including an approach from above. Test two players, expiry with
   no players, a cluster with only unownable grids, a partial claim,
   the last counting grid gone, a discarded anchor and a cluster ended at load.
   Apply all removals before making any player's set. Discovery and expiry
   permanently clear the flag. Leaving visible range only hides a marker.
5. **Messages.** Keep `CommandWire` and channel 21337 for admin commands.
   Use a separate channel for all players. Register on the first update, then
   request a fresh set per connection. Send a new random nonce to the server
   alone. Require it and `fromServer` on every remote reply, refresh, chunk and
   removal, including empty sets. Forwarded traffic can also have `fromServer`
   set. Bind the nonce to the sender, replace it on reconnect and reject old
   data. Never take a position or discovery from a client. Bound requests, bytes,
   reassembly and retries. Send the label and display data since clients have
   no registry. Refresh nearby sets as players move (about twice each visible
   range). Batch changes at most once per second per player. Define the chunk
   schedule against that budget after the spike. Test empty sets, stale,
   missing, duplicate and reordered chunks, malformed data, reconnect and
   delayed character availability. Replace a set only when complete.
6. **Session and display.** Before integrating signals, run the stock client
   against two separately staged Unlisted Workshop items, the core and example
   content, with the probe removed. Decide whether to retain those ids for
   release before creating them. Confirm Hendrik has admin rights on this
   instance. Verify content discovery, the placeholder prefabs
   and a successful admin `/sy theme Farm seed 1` through the real client.
   Check ordinary player refusal separately if a second account is available.
   Wire server work after tracking, with its own
   guard. Keep state per session, tear it down before tracker unload and
   ignore late callbacks. Use the same client display on a host. Filter by
   player range and project from the camera. Test projection and clipping in
   pure logic, verify the HUD in play, and measure update, traffic and drawing
   cost with many signals. Never draw on a dedicated server.
7. **Player acceptance and closeout.** Repeat the hands-on test with the real
   core and test content on the Unlisted build. See a themed cluster, move
   outside visibility and back, discover it, reconnect and reload the save.
   Verify a second undiscovered signal survives. Check expiry and cluster end
   separately. With two players, one approaches while the other watches the
   marker disappear. Record any second-player gap separately from the automated
   two-player checks. Run the full suite, obtain Fable's whole-phase review,
   fix and re-check findings, and update the design, notes, roadmap and handoff.
