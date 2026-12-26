# Testing Scrapyard

Read this before running the in-game suite, the content check or a player server, and before an upload to the Workshop.
How the tools work, and the checks that a player does by hand, are in the [notes on testing](notes/testing.md).

- [In-game suite](#in-game-suite)
- [Content check](#content-check)
- [Evidence](#evidence)
- [Player server](#player-server)
- [Workshop](#workshop)
- [Documents](#documents)

## In-game suite

    powershell -File tools/Run-Tests.ps1

- **Only on `SY-Torch-DevServer`,** never on the player server, and never while another server runs. The script replaces
  the world `SYTest` there. It takes the server from `-ServerPath`, else from `SCRAPYARD_TORCH`, else
  `SY-Torch-DevServer` next to the repository. Check these first.
- **Don't change sources during the run.** It takes about 6 minutes on the server. `-SkipUnitTests` and `-SkipServer`
  run a part.
- Add a new case to `GameTestList` and to [InGameCases.txt](../tools/InGameCases.txt). Read [Writing a
  case](notes/testing.md#writing-a-case) first.
- After running the unit tests by hand, use the freshly built x64 test DLL. `--no-build` on the project can pick a stale
  one.
- **`-FarPlanet`** moves the planet 10,000 km out. Use it at the end of each phase, before a release and after a change
  to code that handles world positions.
- **`-DamagedTable`** adds a session on a damaged save. Use it at the end of each phase and after a change to the
  tracking.
- **When a recorded text differs,** see [Recorded texts](notes/testing.md#recorded-texts) before copying the new one
  over it.
- After a change to the run scripts, see [Checking the run scripts](notes/testing.md#checking-the-run-scripts). When the
  version of the saved table's text changes, [load a world of an older
  build](notes/testing.md#a-world-saved-by-an-older-version).

The last line is the result, and the exit code goes with it:

| Line | Code | Meaning |
| --- | --- | --- |
| `RESULT: passed` | 0 | Everything passed |
| `RESULT: failed` | 1 | A unit test or a case failed, or the engine logged an error |
| `RESULT: run failed: <why>` | 2 | The run itself failed and says nothing about the tests |

## Content check

    powershell -File tools/Check-Content.ps1 -Mod <folder> -Accepted <file>

- The same rules for the server hold as for the suite. What the check does is in the
  [notes](notes/testing.md#checking-a-content-mod).
- The whole converted mod takes about 17 minutes. A few pieces take one, with `-Only` and ids without the mod's prefix.
- Every structure is checked in each of its poses, and a pinned piece at each yaw of its slot. An accepted line is about
  one pose: `X, pose 2: turned up to 9 | why` says nothing about `X` as built or its other poses, and `X: …` nothing
  about a pose.
- **The converted content is dynamic wrecks,** so a run can show a new one that rolls or tips. Find the cause before
  accepting it.
- If only the accepted lines changed, [judge the last results again](notes/testing.md#accepted-findings) instead of
  repeating the run.
- `tools/compare_measures.py` and `tools/compare_themes.py` in SY-Content hold a run against the figures of the
  conversion scripts.
- After a change to lists of yaws or `Poses="false"` in the engine run this check too, as no case of the suite covers
  them.

## Evidence

- Keep the last line of the output, the result files of all sessions with their run ids, and the parts of the Keen and
  Torch logs that belong to them. Both logs are appended to all day.
- `ScrapyardTestResults.txt` ends with `NEXT` after the first session and with `DONE` after the second. The first is
  killed. Only later ones are stopped, and have their unload checked.
- Account ids, passwords and private logs stay out of the repository.

## Player server

Read [Preparing a session with a player](notes/testing.md#preparing-a-session-with-a-player) for the set-up, the world
and how to prove a save. The [checks](notes/testing.md#checks-with-a-player) are there too.

- Run `SY-Torch-Player` without `-testplugin`, and never beside the dev server. `Run-Tests.ps1` must never run against
  it.
- Keep a copy of the server's configuration first.
- After each start look at the log: the server listens on `127.0.0.1:27017`, the mods loaded, and the player is an
  admin. An autosave can take a promotion back.
- Prefer no password while it listens on loopback only. Check that before you remove one. Give Hendrik the address
  together with whether a password is needed.
- Afterwards wait until the player has left and the save is complete. Then stop the server, put the configuration back
  and compare it with the copy.

## Workshop

There are three test items: the core, the example and the signal probe. Their ids are in the [test item
registry](../tools/Workshop/WorkshopTestItems.json). They are separate from any release item. An item may keep an older build
that was tested, so don't expect the newest code in it.

### Rules

- **Hendrik approves each upload:** the exact package and the exact target item.
- **Always update these items, never create a replacement.** An id of `null` in the registry means only that none is
  recorded there, not that no item exists.
- **An item is Unlisted (value 3) from its very first submission.** Never publish it with another visibility first. If
  no tool can guarantee that, stop before the upload and ask Hendrik. Anyone with the link can open an Unlisted item,
  and Steam leaves it out of its global search ([Steam's visibility
  rules](https://partner.steamgames.com/doc/api/ISteamRemoteStorage#ERemoteStoragePublishedFileVisibility)).
- **Never publish from the game's Mods screen.** It makes the item public.
- **Upload only a staged copy outside the repository.** It has the files of the mod that git tracks, without `.gitkeep`,
  `modinfo.sbmi`, caches (`*.sbcB5`), the testing mod, probes and tools. Server configuration, logs, credentials, the
  registry and the id files never go into a package.
- Write ids as decimal strings. Record a new id at once, in the id file and in the registry, also when the submission
  after it fails.
- Never delete, rename or show the item of the signal probe. The tool checks it before every upload and refuses without
  it.

### An update, step by step

    powershell -File tools/Workshop/Publish-TestItem.ps1 -Mode stage -Item ScrapyardCore -Staging <folder>
    powershell -File tools/Workshop/Publish-TestItem.ps1 -Mode update -Item ScrapyardCore -Staging <folder> -Approved <SHA-256>

The other modes are in the [notes](notes/testing.md#the-upload-tool).

1. Commit, then run `stage`. It takes the package from the last commit, writes the manifest with the SHA-256 of each
   file, checks both and lists the files. Show Hendrik the contents and the target, and wait for the approval.
2. Stop the player server. Run `verify`, then `update`, both with the SHA-256 that `stage` printed for the manifest. The
   last line of each must be `Verified item … Unlisted`.
3. Let the player server and an unchanged client download the item. Compare the hashes of the files on both sides with
   the manifest, without the caches the game makes. **A stale copy makes the test invalid.** The client can still have
   an old copy, or load a mod of the same name from its local `Mods` folder. Look in its log which path it loaded.

The dedicated server signs in to Steam anonymously and can download an Unlisted item by its id. Mask account ids in
saved output.

### After a timeout or an error

The tool waits 90 seconds for each answer of Steam, then says
`Steam callback failed or timed out. Inspect the item before retrying.` Steam may have done the work all the same.

- **Never repeat a creation** (`allocate`).
- **An empty id file means** that a creation was tried and its result was not recorded. An item may exist. `allocate`
  writes the empty file before it asks Steam for the item, and the id into it afterwards. `preflight` and `allocate`
  then refuse with `Already attempted or recorded. Do not create another item.`
- **Don't delete the empty file to get on.** Look through Hendrik's Workshop items first, also for one without a title.
  If the item is there, write its id into the id file and the registry and go on with `submit-empty`. Only when it is
  certain that there is none may the file go, and Hendrik decides that.
- **After a timeout in `update`,** run `verify` before anything else. It passes with the old content too. Only the date
  it prints and the hashes of a fresh download show whether the new content arrived. If it did not, `update` can be
  repeated for the same package.
- **After a timeout in `submit-empty`,** run `verify`. If it passes, the submission arrived, and `submit-empty` would
  now refuse because the item has a title. Go on with `update`.
- `Workshop agreement needed` means that the owner has to accept Steam's Workshop agreement. In `allocate` the id is
  already recorded then: don't create again.

## Documents

    python tools/Check-Links.py

After a change to a document, a heading or a file that one links to. It checks every link in this repository and in
SY-Content.
