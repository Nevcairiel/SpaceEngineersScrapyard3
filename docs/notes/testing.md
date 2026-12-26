# Testing

How the in-game suite and the content check work, what to know before writing a case, how to test with a player, and
what has no test and why. The short rules to read before each run are in [Testing.md](../Testing.md). The version of the
game wasn't noted for most of what is said of the game and of Torch here. The runs of December 2026 were on 1.211.019.

- [How a run works](#how-a-run-works)
- [Writing a case](#writing-a-case)
- [What the harder cases do](#what-the-harder-cases-do)
- [Recorded texts](#recorded-texts)
- [The test server](#the-test-server)
- [The test world](#the-test-world)
- [The build](#the-build)
- [Looking at plans without the game](#looking-at-plans-without-the-game)
- [Checking the run scripts](#checking-the-run-scripts)
- [Checking a content mod](#checking-a-content-mod)
- [Far from the origin](#far-from-the-origin)
- [A damaged cluster table](#a-damaged-cluster-table)
- [A world saved by an older version](#a-world-saved-by-an-older-version)
- [Checking a change of the loader](#checking-a-change-of-the-loader)
- [Judging a spawned vehicle](#judging-a-spawned-vehicle)
- [Timing picks and the display](#timing-picks-and-the-display)
- [The upload tool](#the-upload-tool)
- [Preparing a session with a player](#preparing-a-session-with-a-player)
- [Checks with a player](#checks-with-a-player)
- [The game's editor link](#the-games-editor-link)
- [Left on purpose](#left-on-purpose)

## How a run works

`tools/Run-Tests.ps1` tests the run checks themselves, builds the solution, runs the unit tests and then the cases of
the testing mod on the Torch dev server. Its help has the steps and the switches. This part has what the help leaves
out, and the reasons.

### The two sessions

- **The cases run over two sessions of the server,** so that they can check what a save keeps. `GameTestList.First()` is
  the list of the first session, `GameTestList.Second()` that of the second.
- The first session's last case is `half-cluster-saved-first`. It saves the world with `MyAPIGateway.Session.Save()` in
  the update in which its cluster is half placed. It saves when it fails too, so that the second session runs. No other
  case of the two sessions saves. What is to be in the save is prepared by the cases before it, such as
  `table-saved-first` and `session-handover-save`.
- The result of the first session ends with `NEXT passed=<n> failed=<n>` in place of `DONE`. The script then ends the
  server and starts it again on the same world folder, without a fresh copy. The testing mod finds the result that ends
  with `NEXT`, runs the second list and writes one result with the lines of both and a `DONE` line with the counts of
  both.
- A first session with failed cases is still followed by the second. The timeout is for all sessions together.
- **A dev server started by hand on a result file that ends with `NEXT`** runs the second session's cases only. Delete
  the result file to get the first session's.
- A result file is rewritten after every case. So a run that dies shows how far it got, and has no `DONE` line.
- `-DamagedTable` adds a third session, see [A damaged cluster table](#a-damaged-cluster-table).

### What fails a run

- **An error the engine logged.** What the game calls into the engine catches everything and logs `Scrapyard: error: …`
  instead of throwing. No case can read the game's log, so the script looks through the run's part of it. It prints each
  such line, cut after 300 characters, and the run ends with `RESULT: failed`, also when every case passed. A line
  `Scrapyard: settings:` with `ERROR`, `WARNING` or `failed` counts the same.
- **The director's lines.** Each session must have the start line `Scrapyard: director: started, on, …` once and nothing
  else of the session's own director, as the server has no player. A director line before the log's first
  `Loading session:` belongs to no session and is a problem too.
- **The names of the cases.** `tools/InGameCases.txt` lists by hand which cases each session must report. It is kept
  apart from `GameTestList` on purpose: a case taken out of the list, one listed twice and an emptied second list all
  gave `RESULT: passed` before. A case added to or taken out of `GameTestList` is added to or taken out of that file
  too.
- **The form of the report.** The `RUN` line comes first, the `NEXT` or `DONE` line last with the counts of its own
  lines, and only `PASS` and `FAIL` lines between. The final report must begin with the first session's lines, and the
  two `RUN` lines must differ. A session that ran no case is a failed run and not a pass. The checks are functions in
  `tools/RunChecks.ps1`, so `tools/Test-RunChecks.ps1` can feed them made-up reports and logs without a server.
- **The save.** `Sandbox.sbc` and `SANDBOX_0_0_0_.sbs` must be newer than the start of the run after the first session.
- **The world.** Each start must have a `Loading session:` line that names the test world.
- **The settings files.** The first session edits them. The script notes the hashes of `ScrapyardSettings.xml` and its
  `.bak` after the first start and compares them after the second. No `.pending` file may be left.

### The stop at the end

- **The first session is ended without a stop.** A stop would save again, over the save made in the middle of a spawn.
  The script has the plugin write the logs out first and waits for it. Otherwise the last lines, an error among them,
  could be lost.
- **Every later session is stopped, not killed.** After the last line of the report the script writes a request file
  into the instance folder. The plugin `ScrapyardTestHost` looks for it every 30 updates, deletes it and calls
  `Torch.Stop()` from another thread, as `Stop()` waits for the game's thread. It then logs
  `ScrapyardTestHost: stopped: clean`, or what was left. Torch itself doesn't exit when its session stops, so the script
  then ends the process.
- **What must be so after the stop:** the static references of `ScrapyardSession` are null, no variable of the world
  starts with `Scrapyard.` any more, no error line came, and the save at the stop is newer than the request. Its
  `Scrapyard.Table` must have a later clock than the one the session loaded, as the game keeps the loaded one until the
  mod sets another. That save needs `AutoRestartSave`, which the script sets.
- **The end of the unload is taken from `MySession.OnUnloaded`.** The game leaves `MySession.Static` set when Torch
  stops it, so that says nothing.

### What a run changes

- On the dev server only things inside `Instance`: links in `Mods`, the world `Saves\SYTest`, some entries of
  `SpaceEngineers-Dedicated.cfg`, and the files of the last run in the testing mod's storage, which it deletes.
- The world is a fresh copy of `tests/worlds/SYTest` in every run, with autosave 0.
- In the repository only what git ignores. It deletes the game's prefab caches (`*.sbcB5`) under `mods`, as the game
  reads a cache whatever the dates of the files are.
- It refuses to run while a `Torch.Server.exe` of that folder runs, and ends only the process it started, or the one
  that process started in its place.
- The server gets a hidden console window, so that it doesn't take the keyboard. `-ShowServer` shows it.

### How long it takes

The first session takes about 5 minutes, the whole server part about 6, and `-DamagedTable` adds less than half a minute
(measured on 26 December 2026). A stop takes 2 to 3 seconds. The default of 590 seconds for all sessions is enough.

## Writing a case

A case implements `IGameTest`. It goes into `GameTestList` and into `tools/InGameCases.txt`.

### The order of an update

- The game updates session components by `Priority`, and those with the same priority by the full name of the type,
  ordinal (read, `MySession.ComponentComparer`). So `Scrapyard.Game.ScrapyardSession` runs before
  `Scrapyard.Tests.GameTestSession`.
- **A case's update sees the tracker's and the runner's update of the same tick done.** The game's spawn callbacks of
  that tick come before both. Tested: `half-cluster-saved` saw the record in the update its anchor arrived, with the
  truck already `Started` by the runner's step.
- A case that times out fails and gets one call to clean up, if it implements `IAbandonableGameTest`. It must not
  dispose an iterator there, see [the notes on scripts](scripting.md).

### The state of the session

- **A case removes every grid it spawned before it ends,** also when it fails. The cases share one world and run one
  after the other. The exception is a case of the first session that leaves something for the second.
- **It asserts by the id of a cluster, never by a count.** The session's table has the clusters of other cases too,
  among them those of `commands-spawn`.
- **Expected errors go to a log of the case's own.** The constructor of `SpawnRunner` takes an `Action<string> log`,
  which gets every line the runner writes, whole and with the prefix `Scrapyard: `. The case asserts on that. The
  runners of the other constructors and the session's own write into the game's log, where an error fails the run.
  `clusters-tracked` checks each part's errors at the end of the part, and at its own end any error line that no part
  looked at.
- **It can use the session's tracker but must not step it.** The session does that. A second update, or a second tracker
  on the same table, runs the table's clock twice.
- **Handing something to the second session:** `SessionNotes.Set(name, value)` in the first and `SessionNotes.Get(name)`
  in the second. The file `ScrapyardTestNotes.txt` is beside the result file and outside the world on purpose. What the
  world kept is what the cases check, so it can't carry what they expect. `session-handover-save` and
  `session-handover-load` prove that the second session is on the saved world: a random number is noted, set as a
  variable of the world and found again.
- The cases of the second session that look at what was saved use the session's own table, tracker and runner, as the
  session saves those. `half-cluster-saved-second` comes before `table-saved-second`, as it checks its record as the
  load left it. The grids that `table-saved-second` closes come last.
- Each wait has its own deadline. Together they leave time for the clean-up before `TimeoutTicks`.

### Sites

- `LootCase.Site` asks only the ground, not whether a grid stands there. Before a site is used again, every grid of the
  part before must be closed and at least one update must have passed.
- Two hangars of one cluster have the same `Min` for the same block. Find the grid by its piece first, then the block.
- **The sites of the loot cases fit only this test world.** Its ground is rough: most places vary by 13 to 40 m under a
  hangar (measured). The two directions `LootFirst` and `LootSecond` of `TestSites` were found by trying. `LootCase`
  looks at five spots 60 m apart there and takes one with at most 20° slope and 6 m of difference in height. On another
  world these cases fail and name the reason for each spot. Then look for new directions, as it is no fault of the loot.

### Loot

- The session's queue reads the session's registry. A case that wants loot through the session adds its sets to
  `Content.LootRuleSets` and `Content.DatapadSets`, and takes them out when its clusters have left the queue.
- Every cluster that the session's runner spawns gets its loot, also those of other cases. A second runner on the
  session's tracker, with its own `PieceFactory` and pool of placeholders, spawns clusters the queue never hears of.
- Two pieces of one plan that are 39 km apart spawn as one job. Nothing asks about the distance.
- The example hangar's prefab has fixed items: `Freight2` three rifle magazines and a medkit, `Freight3` three
  magazines, the turret ten. `Freight2` comes before `Freight3`, as its `Min.X` is lower.
- The example's profile for buildings, 8° and 2 m, refuses the hangar on most of the test world's ground. So the loot
  cases use a structure of their own that allows 20° and 6 m.
- A fill that throws can be shown with a fixed seed. Inside `MyRandom.Instance.PushSeed(6)` the example's container type
  picks `SemiAutoPistolMagazine` first, `PowerCell` when a selection was left over by a throw, and the first one again
  after `DeselectAll()`.

### Settings

- `settings-first` checks that the server has just written an untouched template. So no case before it may change a
  setting.
- Its last edits are part of the test: `Director.MinGridClearance` 321, `Spawn.SamplesPerTick` 497, then
  `Director.MinPlayerDistance` 2400 and its reset. After that the main file has the first two and `.bak` has all three.
- **No later case may write the main settings file,** not even a change that it takes back. The reset would leave
  another `.bak`, and the check at the second start fails. A case that has to write uses a file name of its own, as
  `commands-spawn` does with `CommandsTest.xml` for the switch of `Logging.Debug`.
- The second start reads a copy of `tests/settings/SecondStart.xml` as `ScrapyardSettingsFixture.xml`. It has a byte
  order mark and a character beyond ASCII on purpose, and `.gitattributes` marks it `-text` so that git keeps its bytes.
- The case has values of its own instead of asking the catalogue. A changed default of these settings needs a change
  here.

### Values that prove nothing

- `PlanBuilder` gives a piece a `MaxSlope` of 90° and a `MaxHeightVariation` of 1000 m unless the test sets others. The
  reach of a piece without a static grid is worked out from these limits, so it is about a kilometre. The check that a
  plan's `Radius` is not over its `RadiusBound` then can't fail. Give a dynamic piece real limits in such a test, for
  example `.Limits(25, 3)`.
- A test that `<Defaults>` are applied must not use the built-in value. The built-in `MaxSlope` is 25, so a test with
  `MaxSlope="25"` passes with the defaults ignored. `RegistryMergerTests` uses 22.
- The random plans of `PlanJobMixedTests` have to meet a line without its first piece at least 50 times, or they prove
  nothing for it. That is rare, as the furrows of the test ground begin 32 m out. With 200 seeds it came 44 times, so
  the furrowed ground gets 400 seeds, and it came 82 times (measured). If it falls under 50 after a change, take more
  seeds. Don't lower the bound.

## What the harder cases do

These need a trick to reach what they test.

| What is tested | Case | How, and what must come out |
| --- | --- | --- |
| The session checks the owners of its themes | `owner-faction-found` | `ContentRegistry.OwnersChecked`, set by `OwnerCheck.Apply` |
| No placeholder prefab in the world | `placeholders-hold` | A pool with other names (`internal` constructor). The piece fails at once, with the reason |
| Repeating a theme, and refusals | `commands-spawn` | The Farm is repeated from a record. Refused are: no `Owner` in the Defaults, a faction that is gone, a theme not for this planet |
| The director throws | `runner-block-budget` | Through `ScrapyardSession.UpdateEngine`. The plan gets no sample in that tick and goes on in the next |
| The ground of a deleted planet | `director-spawns` | The world's origin from the tick after the close. This is the game's own answer |
| A prefab that can't be read | `pieces-stand` | The job fails, with one error line and no grid left. The next truck stands |
| A dynamic piece with no ground under it | `hold-lets-go` | A dumpster 300 m up. Held 60 ticks, at most 3 mm off between two updates, one warning, then 5.15 m lower after 60 more |
| A grid emptied by processing | `processing-clears` | The harvester without its wheel. Five of six grids come, each tracked under its own index |
| A pasted copy | `clusters-tracked` | Never tracked. Claiming or closing it leaves the cluster as it is |
| A grid merged into the cluster's | `clusters-tracked` | Without an owner nothing changes. With a player's block the cluster ends |
| The cluster's grid merged into a static one | `clusters-tracked` | The cluster ends, the surviving grid is not tracked |
| A split of a grid that lost no block, in the engine's own window for splits | `split-custom-window` | Its tracking ends, as for any other split |

- **The throwing director is a function, not a world that throws.** `Director.Update` catches what its world throws, so
  the session's own catch is reached only through the call.
- **The unreadable prefab** is made by holding a use of its file and unloading the definition, as another mod could.
  `PrefabLoader` then refuses to load it.
- **For a pasted copy there is no line of code to break.** The tracker takes grids only from a piece's arrival, a split
  of its own or the loaded table.
- **Neither case for the signals draws anything or uses a network.** `signal-exchange` runs the real protocol with a
  made-up player and a local transport. `signal-session` uses the real handlers and can only see a rejection, as the
  sender on a dedicated server has the id 0. No live player is in `table-saved-first` either: its farm is marked as
  discovered by `SignalScan.Discover`, with a position that the case gives.
- **`commands-spawn` runs as sender 0 and brings its own admin check,** as sender 0 has no rank in the test world. The
  refusal of the real sender 0 is in `signal-session`. No player is in it, so `here`, a player who controls nothing and
  a GPS entry pasted into the chat are run by no test. Hendrik tried `here` and a pasted entry, and both worked.
- **A repeat is compared at the same age,** as a dynamic piece settles after it was let go. `commands-spawn` holds the
  truck and its repeat about 180 m away against each other, each on the map of its own site, in the update after its job
  ended. Measured against the settled first truck, the wheelbarrow on its roof was 0.42 m and 62.6° off. At the same age
  the trucks were 0.065 m and under 0.001° apart in four runs (allowed 0.2 m and 0.1°), and the wheelbarrow, held
  against its truck, at most 0.0056 m (allowed 0.05 m and 0.1°). The 6.5 cm come from ground that slopes another way at
  the other site.
- **A moon for `director-spawns`.** `SpawnPlanet` puts the centre of the planet 28.4 km from the position it is given
  (measured). So the case spawns one far off first to measure that. The gravity of the test planet reaches 103,093 m,
  and a point 1500 m over the moon and 30 km over the planet's ground is in the gravity of both.
- **`director-measured`** counts an evaluation by a change of the evaluation tick in a player's record, and times its
  own second query for grids apart from the director's time. A measurement that didn't complete is marked `INCOMPLETE`.
  Its players are made up.
- **The suite replaces the clipboard and the chat of the reports** by a sink of its own.
- Two rules are in `Engine` so that unit tests reach them: `Guard`, which writes an error of the session's updates once
  and then holds it back, and `SavedTable.TextOf`, for a `Scrapyard.Table` that is no text.

## Recorded texts

A recorded text shows that nothing changed. It doesn't show that it was right. When a test differs from one, it names
the first line that does and writes the whole text it got as `<name>.Actual.txt`. A case of the game writes that beside
the result file, a unit test beside its assembly.

### Prefab measures

`example-prefabs-measured` holds the example's prefabs against `mods/ScrapyardTests/Expected/PrefabMeasures.txt`.
Hendrik decided that the measures are recorded once, reviewed against the prefab files, and must match from then on. So
before the new text is copied over the old one, check against the files:

- each structure is oriented by the block that is expected,
- static and small grids and their parents are as in the file,
- the box of a piece with a single grid is a whole number of cells,
- every grid of a piece with several lies inside the box,
- the block counts are those of the file less what processing removes.

`tools/Check-PrefabBoxes.py` gives a second opinion on the box, as it shares no code with the engine. Run it with
`--without-type RemoteControl --without-name DeleteThisBlock`, which stands in for the processing. It was used on Fence
#01, Silo #01 and `P24_Alien1`. It can't do prefabs with several grids and knows no `Up`, `Forward`, `Yaw`, `Pivot` or
`Footprint`.

**What the example's prefabs are oriented by** (measured): the Remote Control, but for `P24_Alien1`. Three only look
simple:

- Combine Harvester 01 and Excavator #01 have a cockpit too, on a piece without a static grid. It loses only because it
  is not built far enough to work: its integrity is 0.21 in the harvester and nearly 0 in the excavator. Repairing the
  cockpit in the prefab, or a change of what the game calls functional, would change what these pieces are oriented by.
- Tower Crane #04 has a working cockpit on its rotating top. The Remote Control on the static grid wins because the main
  grid is asked first.
- `P24_Alien1` of the base game (`Content\Data\Prefabs\PlanetaryEncounters`) is one static large grid of 100 blocks,
  saved tilted, without a cockpit, seat or Remote Control. It is the example's only piece that goes by the axes of the
  main grid. It depends on a file of the game that an update can change.

### Plans

The unit tests have theirs in `projects/ScrapyardUnitTests/Planning/Recorded`, the case `example-clusters-planned` in
`mods/ScrapyardTests/Expected/ClusterPlans.txt`. Copy a new text over a recorded one only when the change was meant.
These change the plans:

- a rule of the planner or the order of its random draws,
- the step of the sample grid (`GroundSamples.StepFor`), as other points of the ground are read,
- the example content or the measures of its prefabs,
- a game update that changes the planet's heights. This concerns only `ClusterPlans.txt`, as the unit tests use made-up
  ground.

Before recording, check one planned cluster by hand: the gaps of the scatter are within their `Distance`, a fence is
straight and its panels touch, and the heights agree with `GroundOffset`. The plans of the unit tests are printed with 9
significant digits and not more, because the last bit of a sine is not the same on every processor.

### Positions

`Expected/Positions.txt` belongs to `positions-precise`, see [Far from the origin](#far-from-the-origin). Copy
`Positions.Actual.txt` over it only from a run at the origin, and only when the change was meant. Then run with
`-FarPlanet`, which must pass on it.

### The schema fixtures

Some values in the unit tests' content fixtures look doubled and are meant. Don't tidy them up.

- In `Workshop`, `Station` has `MaxHeightVariation` 3 over the 2 of its profile `Low`. If the entry's own value
  got lost, the value itself would change.
- `Hut` writes 2, the same as `Low`, and also the same `Loot` and `Processing`. If its own value got lost, only the
  origin would change. So only `Origins.txt` can catch that, not `Expected.txt`.
- `Station` and `Bay` both end at the rules `Workshop/Clean`. `Station` names them itself in the manifest, `Bay` gets
  them from `Low` in `More.xml`.
- `Depot` takes its placement from a slot profile. The values of `Yard`'s signal come from different sources.
- In `Complete`, `Fence` clears `Processing` and `Loot` with empty values, `Tank` and `Tower` take the profile of their
  pool, `Hangar` has a default loot besides its own, and `Farm` is extended twice, once by its own mod and once by the
  add-on.
- The two sets together have all six kinds of origin.

## The test server

The dev server is `SY-Torch-DevServer`. `SY-Torch-Player` is a separate install for sessions with a player.

### Local mods

- **A dedicated server refuses local mods** (read, and seen). `MyWorkshop.DownloadWorldModsBlockingInternal` returns an
  empty result for any mod with `PublishedFileId == 0` when `Game.IsDedicated` ("Local mods are not allowed in
  multiplayer"). Torch's `ModsDownloadingPatch` then throws on the empty result.
- A second place fails later. The setter of `MyDedicatedServerBase.Mods` calls `ModItem.GetModData()` on every mod to
  add up the sizes of the Workshop items, and a local mod has none ("Mod data not initialized").
- **The plugin `plugins/ScrapyardTestHost` patches both** with a Torch `PatchShim`. For the download step it takes the
  local mods out of the list and puts them back afterwards, at their old places.
- **It must be the same list object.** `ModItem` is a struct, and the step attaches the download data of each Workshop
  mod to the entries of the list it is given. A filtered copy left a Workshop mod of the same world without its data,
  and it failed to load.
- Giving a local mod dummy data doesn't work either. `ModItem.GetPath()` uses the data's folder when data is set, and
  `<ModsPath>\<Name>` only when it isn't.
- With the patch the server loads a local mod from `<instance>\Mods\<Name>`, where a junction works, and compiles its
  scripts as the client does. A Workshop mod in the same world still downloads and loads (tested by hand once).

### Starting it

- `Torch.Server.exe -autostart -nogui -noupdate -testplugin <folder>`. The folder is the plugin's build output,
  `plugins/ScrapyardTestHost/bin/x64/Debug/net48`.
- **`-testplugin` leaves out every other plugin** (read, `Torch.Managers.PluginManager.LoadPlugins`). Torch loads the
  plugins of that folder and returns before it looks at `Plugins`. So a test together with another plugin needs a start
  without the switch.
- `ScrapyardTestHost` is never installed in a `Plugins` folder and never published. It lets a server load local mods
  that players who join are not told about.
- **The server loads the world it ran last, not `LoadWorld`,** unless `<IgnoreLastSession>true</IgnoreLastSession>` is
  set in `SpaceEngineers-Dedicated.cfg`. The last world is recorded in `Instance\Saves\LastSession.sbl`. The scripts set
  the entry. Without it runs once used a stale copy of the world without anyone noticing.
- **When a world doesn't load,** Torch either exits by itself after a while with code -1073741510, or starts itself
  again as a new process. A `.sbc` that is no valid XML causes the second. `End-Server` in `tools/DevServer.ps1` ends
  that process too.

### Logs and results

- The result is at `<instance>\Storage\ScrapyardTests_ScrapyardTests\ScrapyardTestResults.txt`. The folder is named
  after the script assembly. In a game on the client it is the same folder under `%AppData%\SpaceEngineers\Storage`.
- The logs are `Logs\Keen-<date>.log` of the game and `Logs\Torch-<date>.log`. Both are appended to by all runs of a
  day, so read only the part of the current run. They are written with a delay.
- **The testing mod can't report that it didn't compile or load,** as no code runs then, and the result of an earlier
  run stays on disk. So whoever reads a result without the script deletes the file before the start, takes a missing
  file as a failure and looks through the game's log.
- **A mod that doesn't compile** shows in the game's log as `MOD_ERROR: <mod name>`, followed by "Compilation of …
  failed:" and one `MOD_ERROR` block for each message of the compiler, with file, line and text. A mod that fails while
  loading shows as `MOD_CRITICAL_ERROR: <mod name>`. The scripts watch for both while they wait, and stop at once.
- A first update comes about ten seconds after `LoadData`, when the world has finished loading (seen on a client).
- Torch logs an error of its own before the world loads, `Fetching File Details failed`, from its query of the Workshop.
  It has nothing to do with the mods.

### Links to the mods

The links in the `Mods` folders and inside `mods/ScrapyardTests` are directory junctions into the repository. Junctions
need no admin rights, which is why they are used and not symbolic links. **Never delete one with
`Remove-Item -Recurse`:** it can go into the link and delete the sources behind it. `Remove-Link` in
`tools/DevServer.ps1` uses `[System.IO.Directory]::Delete($path, $false)`, which takes only the junction.

## The test world

- `tests/worlds/SYTest` is a survival world with one planet (EarthLike). Its local mods are `ScrapyardTests`,
  `ScrapyardExample` and `ScrapyardExampleAddOn`.
- **It does not load the core mod.** The testing mod gets the core's scripts, `Data\Prefabs`, `Data\Authoring`, `Models`
  and `Textures` by links (`tools/Link-Mods.ps1`). A definition file of the core in any other place is not in the test
  world, unless it gets a link of its own.
- Economy, encounters, cargo ships, container drops, wolves and spiders are off.
- Five grids near the start are the respawn vehicle. They count as player grids for the clearance checks. A case that
  needs clear ground takes a place away from the start.
- Trash removal is off, as the [admin guide](../Admin-Guide.md#set-up-the-world) asks for. No player is on the server,
  so the game could take small dynamic pieces of a case.
- `.gitattributes` keeps git from touching the line endings of worlds and prefabs.
- The session's name decides where the game stores what a mod writes for the world. The committed world is called
  `SY Test`, so a server started by hand on it uses the folder `Saves\SY Test` and not the world's own. The run script
  gives both the name `SYTest`. Only so is the storage of the last run replaced together with the world.

## The build

- `Directory.Build.props` holds the path to the game's `Bin64` in `SpaceEngineersBin`. On a machine with the game
  elsewhere, set the property in `Directory.Build.local.props` in the repository's root. Git ignores that file.
- The projects of the mods use the packages `Mal.Mdk2.References` and `Mal.Mdk2.ModAnalyzers` as in Hendrik's other
  mods, here without the packager.
- **The whitelist analyzer covers linked and generated files too.** It rejects `InternalsVisibleTo` and the assembly
  attributes the SDK generates (`MDK01`). So `GenerateAssemblyInfo` stays off in projects that use it, and a type that a
  unit test needs is `public`.
- **It rejects every type of a referenced project.** So a mod's project can't reference another mod's project. The
  shared source files are compiled into each instead. `Type.Assembly` isn't on the whitelist either.
- `ScrapyardUnitTests` references `ScrapyardTests` and not `ScrapyardCore`. Both compile the core's sources, and every
  type would be there twice.
- `modinfo.sbmi` never goes into the repository, git ignores it. The game writes it when a mod is published, and it
  holds the owner's Steam id and the id of the Workshop item.
- `VRageEditor` comes with the Mod SDK, `SpaceEngineersModSDK` in the Steam library.

## Looking at plans without the game

`projects/PlanPicture` plans a theme of the example content on a made-up terrain and draws the clusters from above, one
cell for each seed. It borrows the content loader and the terrains of the unit tests.

    dotnet run --project projects/PlanPicture -- Farm --seeds 1-6 --slope 5

`--ridges`, `--addon`, `--out` and `--cell` are the other options. The anchor is dark, pieces with a static grid are
blue, those without one orange. An arrow shows the heading, a thin line the parent, and the circles the plan's radius
and its bound.

## Checking the run scripts

`tools/Test-RunChecks.ps1` covers only the reading of made-up reports and logs. After a larger change to `Run-Tests.ps1`
or `DevServer.ps1` make each of these changes, run, and undo it. This was done once, for the first version of the
script.

| Change | What must come out |
| --- | --- |
| A case returns `Failed` with a message | The `FAIL` line with it, `RESULT: failed`, exit code 1 |
| A `.cs` file with a syntax error directly in `mods/ScrapyardTests/Data/Scripts/ScrapyardTests/`. The game compiles it and no project does, so the build passes. Run with `-SkipUnitTests` | `RESULT: run failed` about the mod that did not compile, exit code 2, within seconds and not at the timeout |
| A case that never finishes, with a very high `TimeoutTicks`, and `-TimeoutSeconds 60` | `RESULT: run failed` with the timeout, exit code 2, no server process left |
| A server of the same folder already runs | `RESULT: run failed`, exit code 2, and that server still runs |
| A unit test fails | The in-game tests still run, `RESULT: failed`, exit code 1 |
| `-ServerPath` is a junction to the dev server with a space in its name | `RESULT: passed` |

## Checking a content mod

`tools/Check-Content.ps1 -Mod <folder>` checks any content mod on the dev server, without a player. It never needs the
core mod, as the testing mod has the engine's scripts in it.

    powershell -File tools/Check-Content.ps1 -Mod mods\ScrapyardExample -Output C:\Temp\check

Before the server starts, the manifest and its files are held to `Scrapyard.xsd`. The world then has only the testing
mod and this one, linked as `ContentCheck-<manifest id>`. The default output is a folder `check` beside the mod, the
default timeout 3600 seconds. The exit codes and the `RESULT:` line are those of `Run-Tests.ps1`. A check of the example
takes about a minute, one of the whole converted mod about 17 (measured).

### The steps

Each is a case of the testing mod in `Tests/Content`. `-Steps` picks them.

| Step | Writes | What it does |
| --- | --- | --- |
| `load` | `Messages.txt` | The content must load without an error. Always run |
| `measure` | `Measures.txt` | The measures, in the form of `PrefabMeasures.txt`, a turned pose after its structure |
| `places` | `Places.txt` | Asks at 200 places all around the planet whether each structure can stand there |
| `pieces` | `Pieces.txt` | Spawns every structure, watches it for 900 ticks and measures each piece |
| `themes` | `Themes.txt` | Looks for a site for every theme, 1000 times, and counts what found room |
| `clusters` | `Clusters.txt` | Spawns whole clusters of every theme, until each structure stood once |
| `rows` | `Rows.txt` | No check. Makes [a world to look at](#worlds-to-look-at). Only run when asked for |
| `tour` | `Tour.txt` | The same with clusters of every theme. Not together with `rows` |

### What is spawned

- A structure with pinned slots is spawned once for every structure each of those slots can give, through nested pools
  too. The other slots get their first structure. Chances, counts and conditions are not asked.
- A structure with poses is spawned like that in each of them. What stands in a slot comes in each of its poses and at
  each yaw of the slot.
- One without a static grid is spawned once more, at the steepest place that takes it and is free.
- **The first place tried comes from the structure's own name.** So it stays the same whatever else is checked, unless
  another spawn of the same group has it already. A piece can therefore stand elsewhere with `-Only` than in a whole
  run, and do something else there: Rail Bridge 1A lost a block at place 193 and none at place 1. Set the bound of an
  accepted line from a whole run.
- **Up to 16 spawns stand at once,** each at a place of its own. A spawn that finds none because the others have the
  places that would take it waits for a later group. So `no place` and `dropped` mean that all 200 were asked. Only a
  piece in a pinned slot of a structure is over a limit when it is dropped. For the others the step `themes` says how
  often they find room.

### Poses and yaws in the lines

`CheckJobs.Forms` gives the definitions a structure can stand as. Every step but `load` and `themes` looks at each of
them. A pose that turns the structure stands after its id. The yaw of a piece that has one drawn stands before the
piece:

    Flatliner #01, pose 2, place 3, slope 1.0°, yaw 180, piece 1 Skuda #01, pose 3: moved 0.03 m, …

- An accepted line names the pose too, as in `Flatliner #01, pose 2: turned up to 9 | why`. One without a pose is about
  the structure as built only.
- In a slot with `Poses="false"` nothing is turned.
- The place and the headings of what is as built and at the first yaw are worked out from a text without pose and yaw.
  That keeps the bounds of accepted lines from before there were poses valid.

### How the themes are looked at

A placement job runs for each theme, five times at each of the 200 places, with the site checks and the default settings
of the director and a player who stands still there. It ends where it would spawn. Each job's seed comes from the
theme's id, so a theme does the same whatever else is checked. In `Themes.txt`:

    Theme Works: sites at 986 of 1000, 11 candidates on average
    Theme Works, piece slot 1 (NPC-SY) Tower Crane #04: rolled 0.499 a cluster, 496 at the sites, 178 stood OVER: no room 65 %

- `rolled` is from 100,000 clusters that were only rolled, so it shows the odds of the XML.
- The slots of the theme's structures are told under the theme. Those with the same number and pool are one. An anchor
  that is a line has an entry too, `anchor`, without its first piece.
- More than 20 % of the jobs without a site, or of a slot's pieces without room, is over the limit. A slot with fewer
  than 20 pieces is not judged.
- A theme for other planets has the line `Theme X: not on this planet`.
- A job whose finished plan is refused has no site either. A tall piece can reach nearer to the player than the level
  circle its site was asked for with.

### Which clusters are spawned

- Three of each theme, with the seeds 0, 1 and 2. Then, for each structure and pose that hasn't stood by then, the next
  seed that rolls it in the first theme that can give it, ten times at most.
- What still found no room is `never stood`, as is a structure that no theme gives. With `-Only` it is about the
  structures that the named themes can give.
- `Clusters.txt` writes each piece for itself, as piece 0, but one in a pinned slot of a structure for that structure,
  with its number there. So the accepted lines of `Pieces.txt` hold for clusters too. A line names the theme and the
  seed:

      (NPC-SY) Hangar #01, theme Farm seed 6, place 59, slope 0.0°, piece 3 (NPC-SY) KCLang Truck #03: moved 0.50 m, …

- A line for a row of pieces has their parent's number in the whole cluster.

### The limits

| What | Limit |
| --- | --- |
| A piece | Moves 1 m, or 2 m with several grids, and leans 15° |
| One pinned to a dynamic piece | The same move, measured from its place on that. It may lean any way |
| Its other grids and parts | Move 2.5 m |
| A static grid | Stays static, moves 0.01 m, turns 0.1° |
| The largest grid at the end | Slower than 0.1 m/s |
| Blocks and grids | None may be lost. Grids on wheels and rotors must stay linked |

- `moved` and `turned` follow the largest grid.
- On the example mod dumpsters moved 0.03 to 0.05 m, trucks 0.03 to 0.50 m and harvesters 0.73 to 0.83 m (measured). One
  thing is over a limit there: a part splits off Rail Bridge 1A and ends some 9 m from where it came loose.
- Every static grid is measured, as the largest grid can be a dynamic one. On Rail Bridge 1A it is a train car.
- **How a line of pieces joins** has no limit. After the pieces of a spawn comes a row for each of its lines, such as
  `Hangar 01, place 17, line Track of piece 0: 3 pieces, steps 0.12 -0.31 m, holes 0.0 20.0 m`. A step is the height of
  a piece over the one before it, a hole the open ground between the two. A line that starts at an `Offset` begins with
  the join to its parent. The figures are those of the plan. A line of entries written into the slot is called
  `entries`.

### Accepted findings

- Whatever passes a limit, and every warning of the load, fails the check unless `-Accepted <file>` has a line for it
  with a reason. The forms are in the script's help. An accepted line that fits nothing is told, but fails nothing.
- **When only the accepted lines changed,** the last results can be judged again without a run. Load
  `tools/RunChecks.ps1` with a dot in front and call `Get-Unaccepted` with the lines of `Messages.txt`, `Places.txt`,
  `Pieces.txt`, `Themes.txt` and `Clusters.txt` together and the lines of the accepted file. `.New` of what it returns
  must be empty.

### Worlds to look at

- **`-Steps rows`** stands every structure once in each of its poses and saves the world into the folder `Rows` of the
  output folder. Its list of mods has `ScrapyardCore` and the mod under its manifest id.
  - First come the structures that stand by themselves in any file, then those in pools, both in the order they are
    written. Each file starts a row, so a file with both kinds has rows in two places.
  - A row is 400 m long at most. All pieces look at who stands before the rows, 15 m apart and 30 m from row to row. The
    slots of the buildings take their pools' structures by turns.
  - The layout is tried in the savannah, then at each of the 200 places, until one takes them all. Else the one that
    takes most is used. `Rows.txt` has what stands where.
- **`-Steps tour`** stands three clusters of every theme and saves the world into the folder `Tour` in the same way.
  - Each theme has a row, 500 m from cluster to cluster and from row to row. The place is always the savannah.
  - A cluster looks up to 2 km around its place for the nearest spot where all that was rolled for it has room and that
    is 20 m from the others. Else it takes the one that drops least. So the tour shows the themes at their best. How
    often something finds no room is what the step `themes` tells.
  - The first cluster of a theme has the seed 0. The other two take, of 500 seeds, the one that shows most slots the
    theme has not shown yet, then one with another anchor. `Tour.txt` has what stands where, and what found no room.
- **The savannah** is `CheckPlaces.Savannah`. It was searched in the game's height and biome maps of the EarthLike, with
  the rules of `PlanetGeneratorDefinitions.sbc` for trees, after the first tour had stood in a forest. Biome 85 of the
  maps has no trees, and old grass within 20° of the equator has them only at the edges of woods, in biome 113. So trees
  can stand on 12 % of the tour's area instead of 52 %, and there are about 1/40 of them. The mean slope is 4°, as at
  the first place.
- Such a world has no character of a player, as a save of the server has none. How to make it playable is under [A world
  for Hendrik to look at](#a-world-for-hendrik-to-look-at).

## Far from the origin

A `float` holds a position at 10,000 km only to the metre. Near the origin a slip to `float` costs at most 2 mm on each
axis, which hardly any test sees.

### The far run

- `tools/Run-Tests.ps1 -FarPlanet` moves the fresh copy of the world by (10,000,123.37, −10,000,217.61, 10,000,089.83) m
  and runs the same cases. The committed world isn't changed. The offset is uneven because a `float` still holds whole
  metres there, so a round one would hide a slip.
- The run fails if an entity or a pilot was left behind, or if the game had the planet elsewhere.
- **`positions-precise`** compares the up direction and the ground at 24 places, the pieces of a cluster and its entry
  in the table with `Expected/Positions.txt`. Those figures are taken from the planet's centre, so they hold at both
  places. The pieces are measured while they stand, not as they arrive. `pieces-stand` covers the arrival.
- **`positions-reloaded`** checks in the second session that the save changed none of them.
- Its tolerances are 1e-9 for the up direction, 1 mm for the site and 0.02 m for the rest. The game gives the ground on
  a lattice of 4 to 8 mm, which rounding alone can step over.
- **Why it is no part of every run:** it runs all cases again. Hendrik decided that it runs at the end of a phase,
  before a release and after a change to code that handles world positions.

### What a far test must look like

In the unit tests `FarRun` makes a calculation near the origin and far from it. Both must agree within 1 mm, directions
within 1e-8, and every decision exactly. It then repeats the calculation with one input at a time rounded to `float`,
which must change the result. Otherwise the test could not have seen a slip, and fails.

- **Round only one input at a time.** Two positions rounded alike cancel in a distance, and the slip would not show.
- **Choose places where the rounding moves the input by at least 0.2 m** (`FarRun.LeastRounding`). `FarRun` fails
  otherwise.
- **For a yes or no the data lies 0.1 m inside and 0.1 m outside the limit** (`FarRun.AtTheLimit`), as a slip of less
  than a metre changes no answer elsewhere.
- What is packed for the wire and unpacked is compared with the position from before the rounding.
- A marker is looked at from about 20 m, so that a slip moves it by whole pixels.
- **A case in the game must not only compare a plan with what came of it.** A slip in both would pass. The suite passed
  10,000 km out before there was one far test, which proved little. That is why `positions-precise` has figures recorded
  at the origin. The recorded plans don't replace it, as they have places to 0.1 m only.
- Farther out than 10,000 km no other kind of slip appears, the errors only grow. At 10,000 km they are already 25 to
  500 times the tolerances.
- Put the places of a case at quarter metres, as the zones of `director-spawns` are. Whole numbers would hide the slip.
- A `float` planet centre shows only in the up direction, which it tilts by about 1e-5. So keep the tolerance of 1e-9
  for it.

### What was measured

At the origin and 10,000 km out the suite gave the same results (measured on the state of 22 December 2026):

| | At the origin | Far out |
| --- | --- | --- |
| Up direction, off the recorded | 0 | 1.6e-14 |
| Ground, and centre in the table, off the recorded | 0 m | 0 m |
| Static pieces planned and measured, off the recorded | 0 m | 1.9e-9 m |
| Site in the table, off the recorded | 0 m | 1.1e-9 m |
| Site, centre and static grids after the reload | equal | equal |
| Pieces on arrival, off their places (`pieces-stand`) | 0.0000 m | 0.0000 m |
| Dumpsters after 180 ticks (`loose-pieces-rest`) | moved 0.04 to 0.05 m | the same |
| Truck in `held-parent`, held, then after 300 ticks | 0.004 m, 0.067 m | the same |
| Pin export, off the planet's offset | 0.0006 m | the same |

**The far run sees a slip.** Three casts to `Vector3` were put in one at a time, and each failed it:

| Cast | Failed |
| --- | --- |
| Planet centre in `PlanetTerrain` | `positions-precise`, by the up direction |
| Position in `PieceHandle` | 7 cases, the pieces up to 0.70 m off |
| Start of the ray in `SelectionWorld` | 4 cases, among them `live-selection` |

In the unit tests 37 such casts failed a test. One more, in the reference point of `SupportColumns`, changes nothing, as
the point cancels out. The casts that no test would see are under [Left on purpose](#casts-that-no-far-test-would-see).

**How far a `double` goes.** The largest error of a position in the unit tests, by the distance on each axis:

| Distance | Error |
| --- | --- |
| 10,000 km | 2.7e-9 m |
| 1 million km | 1.7e-7 m |
| 100 million km | 2.2e-5 m |
| 1 billion km | 2.9e-4 m |
| 4 billion km | 1.0e-3 m |

No decision changed at any of them. Directions pass the tests' limit of 1e-8 somewhere between 90,000 km and 1 million
km. The authoring tools refuse a ray beyond 100,000 km. That is a fixed limit and not one of precision, so their tests
with a ray count only in the first row. The game itself was run only at 10,000 km.

### Comparing a client near and far

This finds an error that only a client shows far out.

1. Make two fresh copies of one world with the core and the example mod. Move one of them with `Move-World` of
   `tools/RunChecks.ps1` and the offset of `-FarPlanet`.
2. Join each, go to the same place, turn the director off and spawn the same cluster with the same seed.
3. Take the same screenshots: the Measure box, the Ground preview, the Loot outlines, and a signal's marker while the
   spectator camera goes around it at about 20 m. What looks the same at the origin is no far-out error.

**Only an unplayed world can be moved.** `Move-World` changes the entities in `SANDBOX_0_0_0_.sbs`, not the saved
`Scrapyard.Table` in `Sandbox.sbc`, which would keep the old places. It does not refuse such a world by itself. It takes
a position for one of the world when a coordinate is over 1 km. An entity nearer to the origin would stay, and the
function reports that.

Seen by a player in one Farm at both places, with no error found far out:

| | At the origin | Far out |
| --- | --- | --- |
| Signal marker and a GPS on the same place, from close by | both 12.7 m, on one point | both 20.2 m, on one point |
| Measure, dumpster from the water tower | X -6.73, Z -15.00 m | X -6.74, Z -15.00 m |
| Ground, water tower | slope 4.24°, low -0.47, high 0.53, bottom -0.97 m | the same |
| Loot, symbol off the centre of the container | 1.4 cm | 0.7 cm |

- The dumpster is dynamic and settles by itself, so 1 cm in X is no sign of an error.
- The figures for Loot were worked out from screenshots, where one pixel is about 1 cm. Both mean "no difference found".
- The distance of the marker was not compared with `/sy clusters` far out.

## A damaged cluster table

`tools/Run-Tests.ps1 -DamagedTable` adds a third session. After the graceful stop of the second one, the script cuts the
saved `Scrapyard.Table` in half of the line in the middle of its rows, writes `ScrapyardTestDamaged.txt` next to the
result file and starts the server on that world. The testing mod then runs `GameTestList.Damaged()`, listed under
`[damaged]` in `tools/InGameCases.txt`.

- `damaged-table` checks that the session has no live or ended cluster and no director, that `/sy clusters`,
  `/sy director` and `/sy help` answer, that the error report names the table, and that a save keeps the damaged text
  under `Scrapyard.Table.Unread` beside a new, empty table.
- The script expects exactly one error line about the table in that session and none elsewhere,
  `director: not started, …` in place of the start line, a clean stop, and both variables in the world saved by it.
- **It shows only that no cluster is taken over.** The saved table has only ended clusters by then. A live cluster's
  grids would stay in the world untracked (read, not tested).
- The third session's result takes the usual file. That of the first two is then in `ScrapyardTestResults.Sessions.txt`
  beside it.
- A stop of the second session that saved no table to damage fails the run, with the whole report. A third session that
  does not finish ends the run as `run failed`, and the output says that the first two did finish.

## A world saved by an older version

No script checks this. It was done by hand once, between two builds whose table had the same version. **Do it again when
the version of the table's text changes** (`TableText.Version`, now 2). What must come out is written down before the
run.

1. Let the first session's cases of the old build save a world with live and ended clusters. Keep it, with the notes
   file of the cases.
2. **Load a copy with the shipped mods and no case:** `ScrapyardCore` in the world's list of mods in place of the
   testing mod. Stop the server gracefully.
   - The saved table must be the old one, line for line, apart from the clock and one cluster. `table-saved-first` makes
     that one for a grid that is in no world, so it ends at the load.
   - All grids must be there, the static ones exactly where they were. Dynamic ones may still settle: they moved by up to
     0.34 m when the save came 19 ticks after the cluster was placed.
3. **Load another copy with the testing mod and the cases of the second session,** with the notes of the first. A case
   whose first half the old build didn't have fails, and that is no fault.
4. In both, the settings file is created as the template with nothing set if there was none, the log has no error of the
   mods, the saved world has no `Scrapyard.Table.Unread`, and the stop is clean.

## Checking a change of the loader

The unit tests compare a few fixtures. For a rewrite of how the loader reads fields, where nothing may change, that was
not enough. This was done besides, with a harness that is not in the repository:

1. Keep the old assemblies and content sources outside the checkout before the first build.
2. Load the same inputs with the old and the new build, in separate processes. Take the clean fixtures and a fixed set
   of damaged XML: values left out, typos, empty and blank values, values at and just over a limit, wrong choices,
   inherited values, extensions, a wrong `Mode`, a second `Signal`, a misspelled placement, and numbers just over and
   far over `float.MaxValue`, for scalars and vectors apart. Run it once under the culture de-DE too.
3. Compare the messages in their order, what is left in the registry and the resolved values, for every input, the
   damaged ones too.
4. Compare the origins separately. The dump of the fields leaves `Origins` out.
5. Explain every difference. A count of them is not enough.

## Judging a spawned vehicle

These limits worked for deciding whether a rover jumps (measured), over 600 ticks after the piece is let go:

| Word | Limit |
| --- | --- |
| Settled | 60 ticks in a row with chassis and hubs under 0.02 m/s, the chassis under 0.01 rad/s and the hubs moving no more than 2 mm against the parent. Look at the last 60 ticks again. The spin of the tyres counts separately |
| Lifted | The chassis rises from its low point by more than 50 mm and by more than the control does plus 10 mm. Note the first rise from the arrival too |
| Jumped | Lifted, and nothing touches for 3 ticks in a row |
| Thrown off | Off the deck or higher than its own height over the control, for 60 ticks |

- **Compare only with a control that was saved with the same turn of the wheels.** A good pin alone gave a rise of 64,
  336 and 455 mm with the wheels saved at 45° (small 3×3, small 5×5, large 3×3), and 1 to 2 mm at 0°. The round pivot
  did not change this. A saved vehicle with its wheels near 0° bounces least.
- Test 20° against 50° and 20° against −10° as well. 0° and 45° alone hide a wrong sign.
- Use a flat site, and look that no terrain reaches the deck.
- Write the log out after each group. One write at the end lost part of eight timelines.
- Keep overlap, movement and damage as three separate results.

## Timing picks and the display

The figures that a pick and the display took are in [the notes on authoring](authoring.md). To get figures that can be
compared with them:

- Take a copy of the core with stopwatches, never a package that is also used for acceptance. Look at one pick of the
  normal core too, to see that both hit the same.
- Pick once by hand, then replay that ray through the tool's normal input. Give the station of terminal blocks a twin in
  armour with the same number of blocks and the same extent. Warm both up, then alternate between them, with 30 picks or
  more for each scene and action. Keep refusals and outliers in.
- Time the server's work apart from the drawing, and take the intervals between drawn frames without a pick as well. If
  a long frame falls together with a pick, repeat the whole series. Only a gap that comes back at the same stage counts.
- There is no limit that has to be met.

## The upload tool

`Publisher\PublishTest.exe` in the work folder `SY-Phase10-Work` uploads the core and the example to their test items.
When and how to use it is in [Testing.md](../Testing.md#workshop). What is said here was read in its source.

    PublishTest.exe <mode> <path of WorkshopTestItems.json> <ScrapyardCore|ScrapyardExample> <staging root> <SHA-256 of the manifest>

- It needs `steam_appid.txt`, `steam_api64.dll` and `Steamworks.NET.dll` beside it, so start it from its own folder. For
  everything except `inspect` the Steam client must run, signed in as the owner of the items.
- The package is `<staging root>\<item name>`. The manifest is `<staging root>\<item name>.sha256`, beside the package
  and not in it. It has one line for each file: the SHA-256 in upper case, two spaces, the path relative to the package.
  The last argument is the SHA-256 of the manifest itself, also in upper case, as `Get-FileHash` gives it.
- Every mode first compares the package with the manifest. It refuses a changed file, a file that is not in the
  manifest, and a link.

| Mode | What it does |
| --- | --- |
| `inspect` | Only this comparison, without Steam |
| `verify` | Reads the item: id, app, owner, title, tag `mod`, Unlisted. It says nothing about the content |
| `update` | `verify`, then submits visibility, tag, title, description and content, then `verify` again |
| `preflight` | For a new item: no id is recorded, no id file exists, and none of the owner's items has the title |
| `allocate` | `preflight`, then creates an empty item. Uploads nothing |
| `submit-empty` | The first submission, only for an own item without title and content |

- `update`, `verify` and `submit-empty` need the same id in the registry and in `Publisher\<item name>-test-id.txt`.
  After `allocate` the id has to be put into the registry by hand.
- Every mode with Steam first checks that the item of the signal probe is there, belongs to the same owner, is Unlisted
  and has its title. So **no upload works any more when that item is deleted, renamed or made visible.**
- The tool knows only the names `ScrapyardCore` and `ScrapyardExample`. The converted content needs a change of its
  source and an entry in the registry.
- `TestItemDate.exe` takes the same arguments with the mode `verify` and prints when the item was last updated.
- `PublishProbe.exe` is for the signal probe. Without an argument it only checks the staged scripts against the hashes
  in its source. Its modes are `verify`, `update-unlisted-probe`, `create-unlisted-probe` and `resume-empty-probe`. The
  last is for an own, empty item without a title. A changed probe needs new hashes in the source and a rebuild.
- **Why it sets Unlisted before any content:** Steam gives out the id before it takes visibility and content
  ([sequence](https://partner.steamgames.com/doc/features/workshop/implementation)), and does not say which visibility
  the empty item has. So the tool sets it and checks that this was accepted
  ([`SetItemVisibility`](https://partner.steamgames.com/doc/api/ISteamUGC#SetItemVisibility)).
- The tag of a mod in the Workshop is `mod` (read in the game's code).
- **Why never from the game's Mods screen:** `MyGuiScreenMods` passes `MyPublishedFileVisibility.Public` to
  `MyWorkshop.PublishModAsync` (read in the game's code).
- A small script that stages, inspects and updates, and refuses while `Torch.Server` runs, is
  `Task10\Feedback\Publish-Feedback03.ps1` in `SY-Phase11-Work`. Its paths are from before the folders moved.

## Preparing a session with a player

The suite has no client and draws nothing. So what a player sees, and what goes over a network, is checked by hand on
`SY-Torch-Player` or in single player.

### Rules

- Prepare short instructions for Hendrik, who plays. Ask only for what differs from the sheet. Account ids, passwords
  and private logs stay out of the repository.
- **Take a fresh copy of the world for each run.** Keep a clean one, one with broken settings and one with changed
  content apart, with a session name each. The settings file goes by the session's name, so two saves with one name
  share it. Save As and the game's backups leave that file out, so copy it by hand. Switch the autosave off for a local
  run that has to be repeated.
- **For a report without a line** the world settings `TrashRemovalEnabled`, `StationVoxelSupport`, `ResetOwnership` and
  `EnableSelectivePhysicsUpdates` must be off. Each logs a warning at the start. A warning alone makes `/sy errors` a
  report, though it gives no notice on joining.
- **Clipboard.** Put a text of your own into it before every try, and after copying a command. Paste into a plain editor
  afterwards, also after a refusal and after a late reply. Only the paste shows what was copied.
- **To compare two saves,** use a save of its own, enter `/sy director off` and wait until running jobs have ended and
  the pieces lie still.
- After a trace put `Logging.Debug` back. If nobody had set it before, use `/sy settings reset Logging.Debug` and not
  `false`.
- The effective rights can change with an autosave. Look at them after each start and after an autosave.
- **Say of each check how it is known:** seen on an unchanged client, measured with a changed build, tested
  automatically or read in the source. Mark what could not be tried as unverified, with the reason.

### The player server

- `SY-Torch-Player` is an install of its own, with its own `Torch.cfg`, `Instance` and `Logs`, and without plugins.
  Start it from its root with `Torch.Server.exe -autostart -nogui -noupdate`. Without `-testplugin` it has no patch for
  local mods. So each mod of its world needs the id of a Workshop item. Core and example belong together in the list.
- **For a client on the same PC:** `OnlineMode` `PUBLIC`, `MaxPlayers` 2, `IP` 127.0.0.1, `SteamPort` 8767, `ServerPort` 27017.
  Join by Direct Connect to `127.0.0.1:27017`. The loopback address keeps everyone else out. Don't forward a port. If
  loopback fails, find out why before opening the server further.
- **Which mods a client gets.** The unchanged client checks the list of mods in the checkpoint before it downloads them
  (`MySessionLoader.LoadMultiplayerSession`, read in 1.211.019). A filtered announcement of the server doesn't change
  that list. A client of a Torch server also downloads Torch's own mod `TorchServerMod` (Workshop item 3270275515).
- After an update of an item the client's Workshop cache can hold the old files until it joins the next time. Compare
  the files on both sides after joining, before a result counts.
- **Where a player spawns.** In a creative world a player who joins without a chosen respawn point can get any working
  one, whoever owns it. The normal way checks the access, counts a block without an owner as friendly, and can still
  fail at the check of the position (read in 1.211.019: `MySpaceRespawnComponent`, `MyRespawnComponent`,
  `MyTerminalBlock`).
- The server's configuration (`MyConfigDedicatedData`) writes each administrator as `unsignedLong`, so put the plain
  Steam id into the list.
- `LoadWorld` names the save, and `IgnoreLastSession` must be `true`, or the server loads the world it ran last.
- A second PC can't reach the loopback address. A test with two players needs a second Steam account and a way to
  connect that was agreed before.
- Before a run compare the versions of the game on server and client. An old package, a failed download or a missing
  script is a fault of the setup, not a result.

### Making a world for the player server

The example's Farm needs a planet with an atmosphere. So the world comes from the game's own template
`Content\CustomWorlds\Earth Planet\PC`:

1. Copy it to a new save with a name, path and world id of its own. Never overwrite a save.
2. Take out the template's character with its identity and the entries of its player. Keep the grid `EarthEasyStation`:
   its shared medical room is where a player spawns.
3. Creative, no trash removal, no encounters, drones, cargo ships or economy, no sun rotation. The same settings go into
   the server's configuration.
4. Make the test player `Admin` in `PromotedUsers` of this save only. Never write the account id into the repository or
   into evidence.
5. Put only the ids of core and example into the list of mods, in `Sandbox.sbc` and in `Sandbox_config.sbc`.
6. Keep a copy of the server's configuration first, and put it back byte for byte after the run.

For a later test copy the unused world, not a played one: check that it has no `Scrapyard.Table`. Start with
`/sy director off`, so that a cluster of the director is not taken for the one asked for. A job already under way can
still place its cluster. A refusal can have three causes that are easy to mix up: no admin, unsuitable ground, or
missing content.

### A world for Hendrik to look at

The steps `rows` and `tour` of the [content check](#worlds-to-look-at) save a world. It was made playable twice like
this:

1. The saved world has no player's character. Put the one of the test world into it, in the air before the first row,
   and make it the controlled entity. `stage_tour.py` in the work folder `SY-Phase12-Part2-Work` does this step and the
   next.
2. Give it a session name of its own, Creative, offline, no autosave, no trash removal, a sun that stands still behind
   the player, and a GPS marker at each cluster whose description names the pieces.
3. Turn the director off with a `ScrapyardSettings.xml` in the world's storage, so that nothing else comes. The storage
   goes by the session's name, so a copy of the world needs a folder of that name for its file to be read.
4. Load the world on the dev server once, with the core and the mod (`load.ps1` in the same folder): no error in the
   log, and as many grids as before.
5. The core and the content mod must be links in `%AppData%\SpaceEngineers\Mods`, under the names in the world's list.
   `tools/Link-Mods.ps1` makes the engine's links only. The one of the content mod is made by hand.
6. Copy the world into Hendrik's local saves under a name that isn't there yet. Touch no other save. Nothing is uploaded
   for this.
7. Write a sheet of one page: how to start, the rows with what belongs in each, what to look for, and what is known
   already and needs no note. Hendrik only flies past, for 10 to 15 minutes, and notes what looks wrong. Don't ask for
   anything to be placed or measured.

### Proving that something was saved

- Set the autosave to one minute, in the world and in the server's configuration.
- Check the save while the player is still connected. Never count on an autosave after the player left. Don't take a
  disconnect or a line that announces a save as proof.
- **A save counts when** the last line about saving in the log is `Session snapshot save - END`, `Sandbox.sbc` and
  `SANDBOX_0_0_0_.sbs` are newer than the server's start, both can be read as XML, and `Scrapyard.Table` holds what is
  expected.
- Then note the hashes of the files, let the player disconnect, and stop the server between two saves. Compare the
  hashes again. If another save came in between, check that one. Copy the world away at once, outside the backups the
  game rotates.
- From a private save take only the entry `Scrapyard.Table` as evidence. Mask account ids in logs.
- If a check fails, still clean up: save what evidence there is, put the default core and the server's configuration
  back, and leave both servers stopped.

### Taking and giving back admin rights

This works while the player is connected (seen by a player, and read in the game's and Torch's code).

- Torch's window has the buttons Promote and Demote for the player selected in the list, so start it without `-nogui`.
  If no window comes, look at `NoGui` in `Torch.cfg`.
- `DemoteUser` does nothing for an Owner. On a dedicated server the game makes everybody an Owner who is in
  `Administrators` of the server's configuration. It does that at each load, and first removes the Owners from the save.
- So take the tester out of the configuration and make them `Admin` in `PromotedUsers` of the save.
- One Demote takes an Admin to SpaceMaster. That is enough: for the mod only Admin and above count. One Promote brings
  Admin back. More presses of Demote need as many of Promote.
- **What is right:** with each of the three tools in hand strip, panels and outlines go at the demotion, and a command
  is refused. After the promotion the tool works again, without the old selections.

## Checks with a player

Each was passed by Hendrik unless something else is said. Repeat one after a change to what it covers.

### The authoring tool

Repeat this after a change to the tool, its HUD or the text of the clipboard. Use a copy of the `EarthEasyStation` world
with core and example. Look first that the places are free.

```text
/sy structure "(NPC-SY) Hangar #01" seed 110 at 53700 -26450 11925
/sy structure "(NPC-SY) Hangar #01" seed 110 at 53420 -27000 11925
/sy structure "(NPC-SY) Rail Bridge 1A" seed 110 at 53490 -26725 12230
```

**Measure and one pin all the way round**

1. Spawn the first hangar. `/sy tool`, a second `/sy tool` is refused. Take the meter in hand, select the hangar as
   parent and click the truck in it: Fixed. Paste the pin.
2. Go through the tools with Reload, also with Reload bound to another key. Put the meter away and take it again.
   Parent, placement and the view of each tool must still be there.
3. Move and turn the truck and click it again with the automatic placement. Offset and heading must differ. Choosing
   Fixed by hand doesn't show that the automatic choice works.
4. In a throw-away copy of the example put that paste into the truck's slot in the hangar, and nothing else. Load it,
   spawn the second hangar and measure its truck: the pin must be the same.

**What stands on what**

- The wheelbarrow in the truck's bed: Fixed. A dynamic build on bare ground: Ground. A static hangar as the child: it
  needs Ground, and Fixed is refused.
- A mobile build across the edge of a deck: the automatic choice is refused, the clipboard and the parent stay. Then try
  Fixed and Ground by hand with the same parent. This check stayed inconclusive so far.
- A Hopper Wagon that belongs to Rail Bridge 1A against the bridge, and the other way round: `Measure only`, and the
  clipboard stays, also when a wheel was hit. A truck spawned by itself against the hangar still gives a pin.
- An original hangar with `/sy measure parent as "ScrapyardExample/(NPC-SY) Hangar #01"`: the pivot moves by 1.25 m.

**Ground and Loot**

- The silo at −1.5 m: one notch is 0.25 m, with Shift 0.01 m. Start a trial in chat and copy with the tool, and the
  other way round. The paste must be the attribute on show.
- A rover on the ground and on a raised deck. Move it while another tool is in hand: the trial must ask for a refresh
  before it copies.
- Loot / Inspect: armour leaves the clipboard alone. The small cargo container of the large grid gives `CargoContainer`
  / `LargeBlockSmallContainer`. An oxygen generator gives the type alone, with a warning about the wildcard that is not
  in the paste. Click ports and edges of containers in a wall too, every click must copy. A control panel on a container
  gives the container, as it has no collision.
- Loot / Preview and Overlaps with `ScrapyardExample/BasicLoot`: the small and the large cargo container of large grids
  and the medium one of small grids are rule 1, the small one of small grids rule 2, oxygen generators rule 3. For
  Overlaps use [the set below](#loot-rules-that-overlap). The first notch selects the set on show again, only further
  ones change it. The result ends after 3,600 updates in which it was hidden all the time. `/sy loot clear` leaves the
  other tools alone.

**Display**

- HUD full, light and hidden, first and third person, bright ground, 1920 × 1080 and 3440 × 1440, and a build 200 m
  away.
- Chat open, Alt-Tab, a grid in the paste clipboard: no click may get through, and the next one counts only once all
  keys were up.
- A parent that moves slowly: `Moving snapshot` is in the panel and nothing in the middle of the screen. Cut away a
  measured child within 20 seconds: `Outline hidden · out of range or gone`.
- On a dedicated server fly further away than the sync distance, 3 km in the test world. The parent's line is in the
  panel. Ground says `Out of range · return to refresh` with a grey Refresh, and the wheel, a click with Shift and
  `/sy ground copy` answer with the grid being out of range and leave the clipboard alone. Back there, one click
  refreshes the trial.

### The tool without admin rights

It is needed again when the subtype of the tool changes. On a dedicated server that was just started, with something
known in the clipboard:

1. Join without admin rights and without the tool. `/sy tool` as the first command gives a private refusal and no item,
   and a connected admin sees nothing. Further refusals of this session are silent. In the G menu neither the search nor
   Character Tools and Character Items has the tool. The game's own tools are there.
2. Hand a tool over. In Survival, with creative tools off, the count stays at one. With a controller, D-pad Down goes
   through the weapons and skips it, though it is owned. Look at the round block menu too.
3. Make the player an admin without a reconnect and open G again. The tool is there. Equip it, put it on the toolbar,
   and select a parent so that both panels show. Take the rights away with the tool in hand: both panels vanish.
4. Try the old shortcut and reconnect. The item may still be there. It gives no HUD, no second item, no selection, and
   the clipboard stays, also for a copy that was on its way when the rights were lost.
5. Give the rights back and reconnect. The shortcut and a new selection work. Nothing of the earlier selection returns.

**The same after a restart.** Leave a meter in a container and its shortcut in the toolbar. Disconnect, let the server
save and stop it. Take the admin right away in the configuration **and** in the save's promotions. Join again.

- Settings, signals, reports and `/sy tool` must all be refused. The meter must not be in the G menu. Take it from the
  container and use it through the old shortcut in all three modes: no HUD, no copy, no action, and one refusal in the
  server session.
- After a reconnect without a restart nothing works either, and no further refusal comes.

### Settings and reports

Use Creative.

1. Signals off, `/sy director off`, and two sites in range. Switch `Signals.Enabled` on: both show. Off again, visit
   one, on again: only the other shows. Then `/sy settings reset Signals.Enabled`: they go, and a preview of the tool
   stays.
2. `banana` as a value: refused, and files, value and clipboard are as before.
3. `Director.RunIntervalTicks` to 120: the reply names 60 as active and 120 as pending. After a restart it is 120.
4. While the server runs, change 120 to 180 in the file by hand, then try to change another setting in chat. It must be
   refused as a conflict. File and backup keep their content and their time of writing, and no pending file is left
   behind.
5. In a stopped copy set the interval to 0. After the start 60 holds. The log says so, and an admin gets one notice for
   each new connection, not more. A player who is no admin gets none. `/sy errors` names key, value, file and the
   default used. No setting can be changed in chat until the file is right. The file isn't repaired by itself.
6. In a clean world there is no notice on joining. `/sy errors` says `No errors or warnings.` in chat and leaves the
   clipboard alone.
7. Paste `/sy settings`, one group, `/sy diagnostics`, `/sy content` and `/sy show theme Farm`: each must be whole. A
   single key, a wrong lookup and `/sy director` leave the clipboard alone.
8. `/sy repeat` with a live cluster, an ended one and an unknown id: only the first is repeated.

### Commands and the public chat

This shows that a command did not get into public chat. Torch writes chat to the logger `Chat`, which goes to
`Logs\Chat.log` (read in Torch's code).

1. Write a distinctive ordinary line in global chat.
2. Enter the `/sy` commands to check, also a malformed one such as `/sy director maybe`.
3. Write a second distinctive line.
4. Look at this run in `Logs\Chat.log` of the player server. Both lines must be there and nothing of Scrapyard between
   them.

An empty log proves nothing. If the two lines are missing, global chat was not selected, so repeat it. The game's own
record of commands in the Keen log does hold the valid `/sy` commands. That is no leak.

### The removal rules in a real session

The suite makes its own `SelectionWorld`, so it doesn't show that the one of the real session gets the content and its
removal rules. In a world with the example:

1. Build something of at least two blocks, without a Remote Control, as the rules of the Wheelbarrow take that out too.
   Name one of its terminal blocks `DeleteThisBlock`.
2. Aim at it and enter `/sy measure parent as "ScrapyardExample/(NPC-SY) Wheelbarrow"`. The chat says
   `Support uses the original build, including excluded blocks.`
3. Give the block another name and repeat. It says `Live placement uses the named structure's rules.`

Both times `Parent: Cannot verify saved frame. Check a tracked copy.` comes too. That is right for a build that isn't
the wheelbarrow.

### Loot rules that overlap

No block fits two rules of the example's `BasicLoot`, and the example stays as it is. This small content mod gives a set
for the check of Overlaps. Its loot containers are those of the example, so load both.

```xml
<?xml version="1.0" encoding="utf-8"?>
<ScrapyardManifest SchemaVersion="1" Id="LootTrial">
  <LootRules Id="Overlap">
    <Rule Container="(NPC-SY)CargoContainer-LootContainer" Count="0-6">
      <Block Type="CargoContainer" Subtype="LargeBlockSmallContainer" />
      <Block Type="CargoContainer" Subtype="LargeBlockLargeContainer" />
      <Block Type="CargoContainer" Subtype="SmallBlockMediumContainer" />
      <Block Type="CargoContainer" Subtype="LargeBlockSmallContainer" />
    </Rule>
    <Rule Container="(NPC-SY)Locker-LootContainer" Fraction="0.5">
      <Block Type="CargoContainer" Subtype="SmallBlockSmallContainer" />
    </Rule>
    <Rule Container="(NPC-SY)O2H2-LootContainer" Count="1-8">
      <Block Type="OxygenGenerator" />
    </Rule>
    <Rule Container="(NPC-SY)Locker-LootContainer" Count="1">
      <Block Type="CargoContainer" />
    </Rule>
  </LootRules>
</ScrapyardManifest>
```

- The small cargo container of large grids fits rules 1 and 4, and that is one overlap. The selector that stands twice
  in rule 1 is on purpose: it must not count as two rules. With `BasicLoot` the same block fits rule 1 only.
- **A scan that is hidden by the choice.** With a result on show, scroll to another set and don't click. Go into
  spectator mode nearby, with the tool still in hand, for more than a minute. The old markers must stay, without a
  warning. Back in the character the choice is still open. Go once through Inspect: the choice is gone and the old scan
  is back.
- A failing clipboard can only be tried with a changed build.

### Which grid a pick hit

With `/sy debug on` each Measure pick that worked writes
`Scrapyard: measure Parent hit grid <id> (grid only) reference <id>` into the world's log, or with `cell` and `block`
when the hit block is known. `Parent` stands for a parent pick, else the placement is named.

- A pick that was refused leaves no line. Ground and Loot write none at all.
- It doesn't say if the view was that of a character, a cockpit or a camera. Hendrik picked from a cockpit and through a
  camera block, and both work.

### Rovers for wheel checks

- The game's Gold Rover has its four wheels on the grid of the chassis. It can't show ticks for single wheels or a lost
  trial by a wheel. Take a pasted rover whose wheels are grids of their own.
- The survey of the wheels ran in the game with the cart of six wheels only, on a deck and on level terrain. Slopes, a
  wheel on terrain with the next one on a deck, tyres in the air and more than eight wheels are covered by simulated
  tests alone. Hendrik saw four ticks on a rover on terrain and on a deck.

### Tracking and saving

Use a planet and look at `/sy clusters within 50000` after each step.

1. Take over one block of a spawned grid. The cluster has one counting grid less. Grind that block off again. The grid
   counts again only while another block of it has an owner. Without one it stays out for good. (The second half is a
   later rule, tested but not repeated by hand.)
2. Cut a spawned grid in two. The original is no longer tracked, and the part is not added.
3. Copy and paste a spawned grid. The copy is in no record.
4. Save the world and load it. The list is the same.
5. In single player: Save As under a new name and load that. The list is the same.
6. In single player, with clusters in the world: exit to the menu and start a new world with the mod, without closing
   the game. The list is empty and the first cluster has the id 1. The game keeps the variables of mods for the whole
   process, and the engine takes its own out at the unload. Then load the first world again. Its list is as it was
   saved.

### The director

The test server has no player, so no case shows the director with a real one. Use a planet, content with themes, and
`/sy director` after each step. Never require a cluster: an attempt can fail for the ground, 10 of 100 places with 96
candidates, and then shows as open with a retry.

1. In a new world, stand on the planet. Within half a minute the first attempt has a result. `/sy clusters` names a
   cluster that landed, and its bearing agrees with the HUD compass.
2. Travel more than 6 km and stay there. The distance grows. After the cooldown comes a cluster, a chance roll that says
   no, or a failed attempt. Look whether clusters come ahead, but don't count.
3. With no job, no open attempt, no cooldown and no retry: `/sy director off`, then travel more than 6 km. The travel
   point stays and nothing comes. After `on`, the next evaluation gives one of the results of step 2.
4. Save, leave and load. The director is back at the world setting `Director.Enabled`, `/sy clusters within 50000` still
   names the clusters, and the player is new to the director.
5. Go into a safe zone and out, sit in a seat, die and respawn, fly into orbit and back, and to another planet if you
   can.
6. Watch a cluster arrive from afar, if the sync distance allows it.

### Signals

Only this shows a real visit. Repeat it after a change to discovery, delivery or the drawing. Use a copy of the unused
planet world, and start with `/sy director off`. The defaults are 8 km to see a marker, 2 km from the cluster's edge to
discover it, and 3 seconds visible in every 15. Hendrik saw it alone on the dedicated server, the pause in single
player.

1. Signals off. Stand still. Spawn cluster A within discovery range with `/sy theme Farm seed <n> at <x> <y> <z>`, and B
   and C within 8 km but outside discovery range, far enough apart that B can be visited without discovering C. No
   marker shows. In the save A is discovered and B and C are not: visits count with the switch off, and for a player who
   does not move.
2. Switch the signals on with `/sy settings Signals.Enabled true`. B and C show, A does not, though it is still live.
   Look at `/sy clusters`: a missing marker alone can also mean a lost grid or too great a distance.
3. Time two cycles. Turn past the screen's edges, look at the HUD's modes, third person, a cockpit and a camera. In
   single player also pause.
4. Fly straight up until `/sy clusters within 15000` shows both more than 8 km away. The markers go, and are back after
   returning.
5. Wait just outside the range of B, go well inside during the hidden 12 seconds and stay for more than one scan (120
   ticks). At the next pulse B is gone and C is there. The same after a reconnect, and after a save and a restart.
6. Come near a cluster seated, and stand in a safe zone near one. Both discover it. Steer a ship into the range by
   remote control while the character stays outside: it does not discover, but the marker's distance is the camera's,
   and a marker further than 8 km from the character can show.
7. Remove all counting grids of a cluster with the admin tools, from outside the discovery range. Its marker goes, it is
   gone from `/sy clusters`, and the saved table has a new line `ended|`. As long as one counting grid is left the
   marker stays. The admin list removes connected grids together (`MyEntityList.ProceedEntityAction`). In one case one
   click on a diesel engine took seven tracked grids of a rail bridge. That list shows the name of the grid, the cluster
   table the prefab.

The example's Works has the game's monolith with a beacon of its own (`Strange Signal`, 8 km). It is no marker of the
engine and stays after the discovery.

### The signal probe

`tests/probes/ScrapyardSignalProbe` is a small mod of its own that tests drawing, the camera, the HUD's states and
messages without the core. It is kept for repeat tests, for example after an update of the game. It uses channel 21339
and the chat prefix `/syprobe`, so `/sy` is untouched.

- After joining, the client asks by itself every 120 ticks for a point, at most 30 times, until there is a character.
  After that use `/syprobe show`. It places a point 5 km ahead of the camera, which is not saved.
- `/syprobe large` asks for one reply of 4096 bytes. `/syprobe split` asks for two parts of 2048 bytes, 60 ticks apart,
  and its label comes only when both are there. `/syprobe clear` removes the marker.

What to look at:

1. Stand still, look level, `/syprobe show`: one centred icon with label, colour and distance. Aim at something far away
   and turn without moving: the icon must stay on it, also off the centre. Turn past the screen's edge and right round.
   Then walk towards it: the distance must fall.
2. Cycle the HUD: full and light show the marker, minimal hides it. Look also in third person, a cockpit, a camera view,
   the terminal, the pause menu, without a character and after a respawn, and at a second resolution. Note where the
   game hides its own markers.
3. `large`, `split` and `clear`. On a host only the dispatch in the game is tested. Only a dedicated server shows a
   reply over the network.
4. Leave and load again in the same process: one new handshake and nothing from the old session. On the dedicated server
   reconnect without a restart.

**Reading its logs.** The lines start with `SYProbe`.

- Tell the runs apart by build and by the path of the loaded mod. A client on a server loads the probe from the Workshop
  folder even with the local mod installed.
- Ticks count for one session on one machine. Compare the order and the sequence numbers of two logs, not the ticks.
- `pattern OK` means that the header and each byte of the long test pattern were right. A split has to show one part
  that is held and exactly one application after both. An empty set says `label=empty`.
- On a host the probe hands its answer straight to the client part, so it measures no second way over the network there.
- The probe logs when drawing starts, not each frame. A line about drawing does not prove that the marker was visible,
  so note separately what the player saw. To compare a screenshot with the logged position, hold the camera still and
  look at something in the world away from the centre of the screen.

### The other probes

The [input probe](../../tests/probes/ScrapyardInputProbe/README.md) and the [ground
probe](../../tests/probes/ScrapyardGroundProbe/README.md) each have a README. How the authoring probe is used is in
[tests/authoring](../../tests/authoring/README.md).

## The game's editor link

The suite doesn't use it, and this is why (read in the game's code).

- `VRage.Game.SessionComponents.MySessionComponentExtDebug` listens on loopback TCP 13000, on a client only
  (`IsRemoteDebuggingSupported`).
- It has fixed message structs for the editors of the Animation Controller (`AC…Msg`), Behaviour Tree
  (`SelectedTreeMsg`) and Visual Scripting (`VS…Msg`: entities, waypoints, triggers, save world). No message loads a
  world, runs a command or quits.
- It is not on the mod whitelist (`MySpaceGameDefaultIlChecker`), and network types aren't allowed for mods. A plugin
  could add a handler, but gains nothing over a local pipe of its own.

## Left on purpose

### Points without a test

Hendrik approved this list.

| Point | Why |
| --- | --- |
| `SpawnPrefab` throws at once, or its callback never comes | Nothing we can pass makes the game do it. By reading, the first gives the placeholder back, the second costs one of the 30 until the session ends |
| The catches in `SaveData`, in `BeforeStart` and around the command server, and the reply "the Scrapyard engine is not running in this session" | They need a fault built into the core. The code is short and was read in three reviews |
| `GameDirectorWorld`: a planet or a subscription that throws. The tracker's guard for a single grid | The same |
| `GameDirectorWorld`: a tie of two planets, which goes by entity id | Takes two grounds at exactly the same height. Either is right |
| Autosave, Save As and Torch's save | By reading all call `SaveData`. The mod's own save and the one at shutdown are run |
| A grid claimed at the load | `SavedTableTests` covers the rule, `cluster-claimed` the game's side |
| `PlanChecker`: the heading of a ring piece that faces its parent, and how long a hole in a line is | A finished plan shows neither. `PlanJobLineTests` covers both rules |
| `PlanChecker`: how far ahead the first standing piece of a line is, when the line's first piece was dropped | The plan doesn't have the length of the missing piece. It is checked that the piece is a `LineNext`, lies straight ahead of the `Offset`, and that a piece of the same slot and parent was dropped |
| Headings over 360° or under 0° | Only their direction is used |
| `example-clusters-planned` takes the first planet it finds | The test world has one |
| Over-long `spawned … : <failure>` and error lines | They go through the same fitting as the tested lines |
| Unit tests for the admin check (`CommandServer`) and for the builders `GridSnapshot` keeps | `commands-spawn` and `live-selection` check them in the game |
| Seven of the director's ten kinds of error line. Tested are `Players`, `Evaluating` and `Finding` | Only a fault in the engine itself reaches the others. What its collaborators can provoke is tested |
| Two pieces that count the uses of one prefab | Each holds the prefab only while it is built, so an overlap is chance. `prefab-loader-counts` covers the counting |
| `SpawnRunner` passes on an owner of 0 | A rule for callers. The commands and the director refuse such a faction |
| Paths through a client | The dev server has none. Some were seen in player runs with one account |
| `EnableSelectivePhysicsUpdates` on | An empty server then simulates nothing, so the suite can't answer it. By reading, a dynamic piece far from every player stays where it was set until one comes near. The setting is off by default and the engine warns about it |
| That the ends the tracker holds are released when it unloads | The session is over by then, nothing depends on it |
| `Director.TakeOut`, that a job uses `ThemeDraw`, the asking of a cluster's other grids after a split, which armour part `split-three-parts` closes | No difference shows from outside, or the case can't choose the part |

### Lists of yaws and `Poses="false"`

No case of the suite covers them. Unit tests do. In the game they ran only in the content checks of the converted mod,
which uses them in hangars and service stations. So after a change to either, run the content check too.

### A gap in the content check

A structure whose poses are all turned is not looked at as built, though a scattered or line slot with `Poses="false"`
stands it like that. In a pinned slot of a structure it is looked at.

### Casts that no far test would see

- a reserved site in the director's count for an area
- the travel point after a chance that said no, and the place kept for the landing
- the overlap of two pieces that lie on a slope
- the delivery range of a signal
- the distance travelled in the director's status, and the order of the cluster list

Take care of them by reading when that code changes. Also not covered far out: the reply of a Measure request in the
unit tests, as it holds no world position, and `signal-exchange`, whose places are near the world's origin also with
`-FarPlanet`. It tests the exchange and not positions.
