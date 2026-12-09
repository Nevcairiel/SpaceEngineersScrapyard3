# Phase 2: Automatic Test Runs Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** One command that runs the unit tests, runs the in-game tests on the Torch dev server
with no window, and reports pass or fail.

**Architecture:** A small Torch plugin, loaded only for test runs, lets the dedicated server
load local mods. A PowerShell script prepares a fresh copy of a test world, starts the server,
waits for the testing mod's result file, stops the server and reads the result and the game
log. The plugin does nothing else; the script ends the server process itself.

**Tech Stack:** Torch plugin on .NET Framework 4.8 with `Torch.Server.ReferenceAssemblies`
(as `D:\Modding\SpaceEngineers\Plugins\GravityIncrease`); Torch's `PatchShim` patching; Windows
PowerShell 5.1.

**Spec:** `docs/Scrapyard-Reimplementation-Design.md` §13a, layer 3 of the tests. Notes:
`docs/Scrapyard-Implementation-Notes.md`, *Testing and tooling*. Roadmap:
`docs/plans/2026-12-09-roadmap.md`.

## What is already known

- A dedicated server refuses local mods: `MyWorkshop.DownloadWorldModsBlockingInternal` returns
  an empty result for any mod with `PublishedFileId == 0` when `Game.IsDedicated`, and logs
  "Local mods are not allowed in multiplayer." Torch's own `ModsDownloadingPatch` then throws on
  the empty result and the server exits. (Seen on the dev server, 2026-12-09.)
- Torch starts unattended with `-autostart -nogui -noupdate`, and `-testplugin <folder>` loads a
  plugin from a folder without installing it. With `-testplugin`, only that plugin is loaded.
- The dev server is at `D:\Modding\SpaceEngineers\SY-Torch-DevServer`, instance folder
  `Instance`. It may be started, stopped and changed freely.
- On the client, the result file lands in `Storage\ScrapyardTests_ScrapyardTests\` under the
  game's data folder. On the server the data folder is the instance folder (to confirm in
  task 1).

## Global Constraints

- Hendrik reviews every task. A task ends with "Stop for review". Commit the task once he has
  approved it, and not before.
- All files are written with LF line endings; indentation follows `.editorconfig`.
- The plugin is for the dev server only. It is never installed into a server's `Plugins`
  folder and never published; it is loaded with `-testplugin`.
- The script never ends a process it did not start, and never deletes outside the dev server's
  instance folder.
- Mod scripts stay C# 6 and whitelisted; the plugin is ordinary C# and may use anything.
- Don't re-create what Torch, the game or .NET already provide.
- Ask Hendrik when something is unclear. Do not assume.

## Review Focus

1. **A server is already running from that folder.** The script refuses to start and ends no
   process. (Task 2)
2. **The testing mod fails to compile.** The run is reported as failed, never as passed from an
   old result file. (Task 2)
3. **The server hangs or never writes `DONE`.** The script gives up after the timeout, ends the
   process it started and reports a failed run. (Task 2)
4. **Paths with spaces.** The test world's folder and the repository path may contain spaces.
   (Task 2)
5. **The patch touches only local mods.** A Workshop mod in the same world is still downloaded
   and checked as before. (Task 1)

## File Structure

```
plugins/
  ScrapyardTestHost/
    ScrapyardTestHost.csproj     Torch plugin; sources sit beside the project file
    manifest.xml
    Plugin.cs                    entry point, logs that it is active
    LocalModsPatch.cs            lets a dedicated server load local mods
tests/
  worlds/
    SYTest/                      the test world: Sandbox.sbc, Sandbox_config.sbc,
                                 SANDBOX_0_0_0_.sbs and the planets' .vx2 files
tools/
  Run-Tests.ps1                  unit tests, then the in-game tests on the dev server
mods/ScrapyardTests/Data/Scripts/ScrapyardTests/Tests/Cases/
  PlanetSurfaceTest.cs           in-game case: terrain can be queried with no player near
```

`plugins/` holds sources and project file together, as Hendrik's other Torch plugins do; it is
not a mod, so the `mods/` and `projects/` split doesn't apply.

---

### Task 1: The test host plugin

Proves the one thing phase 2 rests on: with the download check patched, a dedicated server
loads and compiles a local mod.

**Files:**
- Create: `plugins/ScrapyardTestHost/ScrapyardTestHost.csproj`, `manifest.xml`, `Plugin.cs`,
  `LocalModsPatch.cs`
- Modify: `Scrapyard.sln` (add the project)

**Interfaces:**
- Produces: a build output folder `plugins/ScrapyardTestHost/bin/x64/Debug/net48/` that holds
  `ScrapyardTestHost.dll` and `manifest.xml`, for `-testplugin`.
- Produces: log line `ScrapyardTestHost: active, local mods are allowed on this server` in the
  Torch log when the plugin is loaded.

- [ ] **Step 1: Write the project**

Follow `D:\Modding\SpaceEngineers\Plugins\GravityIncrease\GravityIncrease.csproj`: `net48`,
`x64`, package `Torch.Server.ReferenceAssemblies` `1.3.*-master*` with `ExcludeAssets="runtime"`,
restore source `https://ng.zznty.net/v3/index.json`, `manifest.xml` copied to the output. No
WPF, no Fody, no lock file. `manifest.xml` has name `ScrapyardTestHost`, a new GUID and
version `v0.1.0`.

- [ ] **Step 2: Write `Plugin.cs`**

`public class Plugin : TorchPluginBase`. `Init` calls the base and logs the line above with
NLog.

- [ ] **Step 3: Write `LocalModsPatch.cs`**

A `[PatchShim]` static class, as in
`D:\Modding\SpaceEngineers\Plugins\RespawnLocation\RespawnLocation\MySpaceRespawnComponentPatch.cs`,
with two patches (changed during task 1; the reasons are in the notes file):

- A prefix and a suffix on
  `MyWorkshop.DownloadWorldModsBlockingInternal(List<ModItem> mods, CancelToken cancelToken)`.
  The prefix removes the local mods (`PublishedFileId == 0`) from the list in place and
  remembers them with their positions; the suffix inserts them again at those positions. The
  list object must stay the same, because the game attaches each Workshop mod's download data
  to its entries.
- A prefix on the setter of `MyDedicatedServerBase.Mods`, which replaces the value with a copy
  without local mods. That list is only what the server announces to joining players.

It logs each local mod it lets through, by name.

- [ ] **Step 4: Build**

Run: `dotnet build Scrapyard.sln`
Expected: 0 errors; `plugins/ScrapyardTestHost/bin/x64/Debug/net48/ScrapyardTestHost.dll` and
`manifest.xml` exist. The unit tests still pass: `dotnet test Scrapyard.sln`, 66 passed.

- [ ] **Step 5: Run the dev server with the plugin**

The instance already has the world `Saves\SY Test`, the link `Mods\ScrapyardTests` and the
`LoadWorld` entry from the spike. Delete `Instance\Storage` if it exists, then start:

`Torch.Server.exe -autostart -nogui -noupdate -testplugin "<repo>\plugins\ScrapyardTestHost\bin\x64\Debug\net48"`

Wait up to four minutes for `ScrapyardTestResults.txt` under `Instance\Storage`, then end the
process.

Expected:
- Torch log: `ScrapyardTestHost: active, local mods are allowed on this server`.
- Game log (`Logs\Keen-<date>.log`): no "Local mods are not allowed in multiplayer", no
  exception while loading the world, `Scrapyard: core loaded`,
  `Scrapyard tests: passed=1 failed=0`.
- Result file: `PASS core-is-linked` and `DONE passed=1 failed=0`.

If the world loads but the mod is not compiled, or the prefix is not applied (the parameter
keeps the local mod), stop and report what the logs show. Do not try other patches without
Hendrik's decision; the fallback from the roadmap is driving a game client.

- [ ] **Step 6: Check the patch leaves Workshop mods alone**

Add a Workshop mod to the copied world's `Sandbox_config.sbc` on the dev server (one small mod
Hendrik names), run again.
Expected: the game log shows that mod downloaded and loaded, and the local mod still loads.
Remove the entry afterwards.

- [ ] **Step 7: Record the findings**

In `docs/Scrapyard-Implementation-Notes.md`, *Testing and tooling*: the local-mod rule and the
patch, where the result file lands on the server, how long a start takes, and what the process
does when ended from outside.

- [ ] **Step 8: Stop for review**

---

### Task 2: The test world and the run script

**Files:**
- Create: `tests/worlds/SYTest/` (from `Instance\Saves\SY Test` on the dev server, without
  `Backup`, `thumb.jpg` and `*.sbsB5`)
- Create: `tools/Run-Tests.ps1`
- Modify: `.gitattributes` (new): `tests/worlds/** -text`, so git never rewrites a world file

**Interfaces:**
- Consumes: the plugin's build output folder and log line (task 1); the result file format of
  phase 1 (`RUN`, `PASS`, `FAIL`, `DONE passed=<n> failed=<m>`).
- Produces: `tools/Run-Tests.ps1 [-ServerPath <path>] [-TimeoutSeconds <n>] [-SkipUnitTests] [-SkipServer]`
  - `ServerPath` defaults to the environment variable `SCRAPYARD_TORCH`, else
    `D:\Modding\SpaceEngineers\SY-Torch-DevServer`. `TimeoutSeconds` defaults to 300.
  - Exit code 0: everything passed. 1: at least one unit test or in-game test failed.
    2: the run itself failed (build error, server already running, mod didn't compile, no
    result, no `DONE` line, timeout).
  - The last line of output is `RESULT: passed`, `RESULT: failed` or `RESULT: run failed: <why>`.

- [ ] **Step 1: Add the test world**

Copy the files and add the `.gitattributes` entry. Check with `git status` that the world's
files are added unchanged in size.

- [ ] **Step 2: Write `Run-Tests.ps1`**

In this order; a failure in one step stops the run with the exit code above:

1. `dotnet build Scrapyard.sln`, then `dotnet test Scrapyard.sln --no-build` unless
   `-SkipUnitTests`. Unit test failures don't stop the run; they are remembered for the exit
   code.
2. Unless `-SkipServer`:
   1. Refuse if a `Torch.Server` process whose executable is under `ServerPath` is running.
   2. Make sure the links exist by calling `Link-Mods.ps1 -GameModsPath <ServerPath>\Instance\Mods`.
      It links the three mods into the server's mod folder and the core's scripts into the
      testing mod. A non-zero exit code from it stops the run.
   3. Replace `Instance\Saves\SYTest` with a fresh copy of `tests\worlds\SYTest`, and set
      `LoadWorld` in `Instance\SpaceEngineers-Dedicated.cfg` to it.
   4. Delete `Instance\Storage\ScrapyardTests_ScrapyardTests\ScrapyardTestResults.txt` if it
      exists. Note the current length of the game log, so only this run's lines are read.
      Set `AutoSaveInMinutes` to 0 in the copied world, so nothing writes into it during a run.
   5. Start `Torch.Server.exe -autostart -nogui -noupdate -testplugin <plugin folder>` and keep
      the process object.
   6. Wait until the result file has a `DONE` line, the process exits, the game log shows the
      mod failed to compile or load, or the timeout passes. (The log check while waiting was
      added during task 2, so a compile error ends the run in seconds, not at the timeout.)
   7. End the process it started, if it is still running, and wait for it to exit.
   8. Read this run's part of the game log for the mod's compile errors (the exact text is
      found in step 4 below). Print the result file. Decide the outcome.

Quote every path; the script must work when the repository path or `ServerPath` has spaces.

- [ ] **Step 3: Run it: everything passes**

Run: `tools\Run-Tests.ps1`
Expected: unit test summary, the result file's lines, `RESULT: passed`, exit code 0, no
`Torch.Server` process left.

- [ ] **Step 4: Run it: each failure is caught**

Make each change, run, check, undo:

| Change | Expected |
|--------|----------|
| `CoreIsLinkedTest` returns `Failed` with message `forced` | `FAIL core-is-linked: forced`, `RESULT: failed`, exit code 1 |
| A file `Stray.cs` with a syntax error directly in `mods\ScrapyardTests\Data\Scripts\ScrapyardTests\`, which the game compiles and no project does; run with `-SkipUnitTests` | `RESULT: run failed: the testing mod did not compile`, exit code 2. Record the game log's exact error line in the notes and use it in the script. |
| A case that never finishes with a timeout of 100000 ticks, run with `-TimeoutSeconds 60` | `RESULT: run failed: timed out`, exit code 2, no process left |
| A second `Torch.Server.exe` from the dev server already running | `RESULT: run failed: a server is already running`, exit code 2, that process still running |
| A unit test that fails | in-game tests still run; `RESULT: failed`, exit code 1 |
| `-ServerPath` pointing to a copy of the dev server in a folder with a space in its name (a junction to it is enough) | `RESULT: passed`, exit code 0 |

- [ ] **Step 5: Record how to run the tests**

In `docs/Scrapyard-Implementation-Notes.md`, *Testing and tooling*: the command, the exit
codes, what the script changes on the dev server, and the rule that the result file is deleted
before each run.

- [ ] **Step 6: Stop for review**

---

### Task 3: Terrain can be queried with no player near

Settles the roadmap's open point for the planner and spawn phases: on a server with nobody on
it, a planet's surface height and gravity can still be read.

**Files:**
- Create: `mods/ScrapyardTests/Data/Scripts/ScrapyardTests/Tests/Cases/PlanetSurfaceTest.cs`
- Modify: `mods/ScrapyardTests/Data/Scripts/ScrapyardTests/Tests/GameTestList.cs`

**Interfaces:**
- Consumes: `IGameTest`, `GameTestContext`, `GameTestStatus` (phase 1); `Run-Tests.ps1`
  (task 2).
- Produces: in-game case `planet-surface-query`.

- [ ] **Step 1: Check the calls in the game's code**

Before writing, confirm in the decompiled game (see the notes for how) and with the whitelist
analyzer: how a mod finds the planets of a world, `MyPlanet.GetClosestSurfacePointGlobal`, and
natural gravity at a point (`MyAPIGateway.Physics.CalculateNaturalGravityAt`). Note in the
notes file which calls are used and whether they need loaded voxel data.

- [ ] **Step 2: Write the case and add it to the list**

`planet-surface-query`, timeout 600 ticks. For the first planet found:
- take eight points on a sphere of twice the planet's average radius around its centre, and
  ask for the closest surface point of each;
- pass when every surface point lies between the planet's minimum and maximum radius from the
  centre (a small tolerance of 1 m), the eight distances are not all equal (the answer is real
  terrain, not a plain sphere), and gravity at each surface point is non-zero and points
  towards the centre within 5 degrees;
- fail with a message naming the first value that is off;
- fail with `no planet in the test world` if none is found.

- [ ] **Step 3: Run**

Run: `tools\Run-Tests.ps1`
Expected: `PASS core-is-linked`, `PASS planet-surface-query`, `RESULT: passed`.
If the case fails on the server, load the `SY Test` world in the game client as well and
compare: a pass there and a failure on the server means terrain needs a player near, which is
reported to Hendrik before anything else is planned.

- [ ] **Step 4: Record the finding**

In the notes: whether terrain and gravity queries work on an empty server, and how long the
case took.

- [ ] **Step 5: Stop for review**
