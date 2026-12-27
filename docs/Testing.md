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
- **It has no password,** as it listens on `127.0.0.1` only. Check that before each start.
- Afterwards wait until the player has left and the save is complete. Then stop the server, put the configuration back
  and compare it with the copy.

## Workshop

The release item, for players:

| Id | Title | Mod |
| --- | --- | --- |
| 3863933174 | `Scrapyard 3.0 - Core` | `mods/ScrapyardCore` |

The test items. They are separate from any release item, and each may keep an older build that was tested, so don't
expect the newest code in it.

| Id | Title | Mod |
| --- | --- | --- |
| 3856055120 | `Scrapyard Core (development test)` | `mods/ScrapyardCore` |
| 3856055153 | `Scrapyard Example (development test)` | `mods/ScrapyardExample` |
| 3855806580 | `Scrapyard Signal Probe (development test)` | `tests/probes/ScrapyardSignalProbe`, finished |

How to upload is in the [readme of the upload tool](../projects/WorkshopUpload/README.md). What follows holds besides.

### Rules

- **Hendrik approves each upload:** the exact package, the exact target item and the change note. He also decides after
  a creation that may have failed whether another one is made.
- **Always update these items, never create a replacement.**
- **An item is Unlisted (value 3) from its very first submission.** Never publish it with another visibility first. If
  no tool can guarantee that, stop before the upload and ask Hendrik. Anyone with the link can open an Unlisted item,
  and Steam leaves it out of its global search ([Steam's visibility
  rules](https://partner.steamgames.com/doc/api/ISteamRemoteStorage#ERemoteStoragePublishedFileVisibility)).
- **Never publish from the game's Mods screen.** It makes the item public (read in the game's code).
- **Upload only what `stage` made.** The testing mod, tools, server configuration, logs and credentials never go
  into a package.
- Write a new id into the tables above at once, also when the submission after it fails.

### Around an update

1. Write a simple change note for the players and admins: a few short sentences or a short list on what is different for
   them since the last upload, in the words of the wiki. Leave out the code, the tests and this project. If nothing
   changes in play, say so. An update of a test item needs none.
2. Show Hendrik the change note, the list of files that `stage` printed and the target, and wait for the approval of all
   three.
3. Stop the player server before `update`.
4. Let the player server and an unchanged client download the item. Compare the hashes of the files on both sides with
   the manifest, the `.sbcB5` files too. **A stale copy makes the test invalid.** The client can still have an old copy,
   or load a mod of the same name from its local `Mods` folder. Look in its log which path it loaded.
5. After an update of the release item, [publish the schema](#the-schema-on-the-web).

The dedicated server signs in to Steam anonymously and can download an Unlisted item by its id. Mask account ids in
saved output.

### The schema on the web

Authors name `https://scrapyard3.1f0.de/v1/Scrapyard.xsd` in their files. A GitHub Action, `.github/workflows/site.yml`,
publishes it with the start page in `site`, both from `master`. It only runs when it is started, on GitHub under Actions
or with:

    gh workflow run site.yml

- **Not with every push,** as an editor would then suggest what the mod on the Workshop doesn't know yet.
- If `master` is already ahead of the uploaded mod, add `-f commit=<commit>` with the full id that `stage` printed.
- Run it also after a change to the start page.
- The domain is set in the Pages settings of the repository, and a CNAME of `1f0.de` points to `nevcairiel.github.io`.
  Cloudflare's proxy stays off for it.

## Documents

    python tools/Check-Links.py

After a change to a document, a heading or a file that one links to. It checks every link in this repository and in
SY-Content, and the rules for the pages in `wiki`.

The unit tests hold the pages of the wiki to the code: every command and setting that a page names must exist, and every
`xml` block of a written page must load without an error or a warning. An example is seldom a whole file, so the test
puts it where it belongs. For an element it doesn't know yet, add its place to `WikiExampleTests.Surround`.

**Nothing holds the rest of a written page to the code:** defaults such as "6 km", limits, quoted messages and XML in the
middle of a line. After a change to one of these, search `wiki` for it.

**A page of the wiki** starts with its title, which is also its file name with `-` for spaces, and stands in
`_Sidebar.md`. Long titles wrap there. A page links to another with `[text](Structures.md#which-way-it-faces)` and to
nothing else of this repository. `_Footer.md` stands under every page. The link check reports what the script can't
publish.

**The wiki is published by a GitHub Action,** `.github/workflows/wiki.yml`, after each push to `master` that changes
`wiki`. It checks nothing, so run the link check and the unit tests before. What was edited in the browser is lost, as
the wiki becomes what the folder is. To see the result before a push, clone the wiki and run:

    python tools/Publish-Wiki.py wiki <the clone>
