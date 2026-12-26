# Testing Scrapyard

Read this before running the in-game suite or a player server, and before an upload to the
Workshop. How the runner works and what it checks is in the
[notes](Scrapyard-Implementation-Notes.md#running-the-tests).

## In-game suite

- Use `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590` only on `SY-Torch-DevServer`.
  It replaces the world `SYTest`. Isolate storage and logs.
- Register cases in `GameTestList` and [InGameCases.txt](../tools/InGameCases.txt).
- Freeze sources during the run. Use the freshly built x64 test DLL. Project-level
  `--no-build` can select a stale assembly.
- Run the suite with `-FarPlanet` and with `-DamagedTable` at the end of each phase. Also run
  `-FarPlanet` before a release and after a change to code that handles world positions, and
  `-DamagedTable` after a change to the tracking.

## Content check

- Use `powershell -File tools/Check-Content.ps1 -Mod <folder>`, also only on `SY-Torch-DevServer`
  and never beside another server. What it does is in the
  [notes](Scrapyard-Implementation-Notes.md#checking-a-content-mod-phase-12).
- Every structure is checked in each of its poses, and a pinned piece at each yaw of its slot.
- An accepted line is about one pose: `X, pose 2: turned up to 9 | why` says nothing about `X` as
  built or its other poses, and `X: …` nothing about a pose.

- The whole mod takes about 16 minutes, a few pieces one, with `-Only` and ids without the mod's prefix.
- The converted content is loose wrecks, so a run can show a new one that rolls or tips. Find the cause
  before accepting it. If only `accepted.txt` has changed, judge the last results again instead of
  repeating the run.
- `tools/compare_measures.py` and `tools/compare_themes.py` in SY-Content hold a run against the scripts'
  own figures.

## Evidence

- Keep `RESULT: passed`, both `ScrapyardTestResults.txt` reports with run IDs and matching
  timestamped Keen excerpts. Check both logs.
- Expect `NEXT` after the first save and `DONE` after reload. The first session is killed. Only
  later ones are stopped gracefully and have their unload checked.
- Use a private log sink for expected failures and assert by cluster ID.

## Player server

- Run `SY-Torch-Player` separately, without `-testplugin`. Never run both servers together.
- Verify the loopback bind before removing the temporary password. Confirm `127.0.0.1:27017`,
  mod load and effective admin after each start. Autosaves can lose promotion.
- Give Hendrik the address and password requirement together. Prefer no password on loopback.
  Keep Steam IDs private.
- After disconnect and save completion, stop the server and verify the restored configuration.

## Workshop

- Follow the [upload procedure](plans/2026-12-13-phase-10-signals.md#workshop-access) and the
  [test item registry](../tools/WorkshopTestItems.json).
- Verify staged files and obtain approval for each exact package and target.
- Check downloaded hashes on both sides. Test items may retain tested builds.
