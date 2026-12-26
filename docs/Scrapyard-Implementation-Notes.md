# Scrapyard implementation notes

These notes distinguish findings from the installed game code, automated
test results and player observations. For the tested baseline
and next step, see the [handoff](Handoff.md).
The [design](Scrapyard-Reimplementation-Design.md)
also includes proposals for later phases.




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
