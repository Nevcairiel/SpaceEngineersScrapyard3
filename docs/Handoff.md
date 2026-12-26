# Scrapyard handoff

The state, the next step and all open work. What was decided to stay as it is stands in the [notes](notes) under *Left
on purpose* of its topic. The rules are in [CLAUDE.md](../CLAUDE.md), how to run tests and uploads in
[Testing.md](Testing.md).

- [Start here](#start-here)
- [The wiki](#the-wiki)
- [For Hendrik to decide](#for-hendrik-to-decide)
- [Open player checks](#open-player-checks)
- [Small open work](#small-open-work)
- [Later features](#later-features)
- [Before a public release](#before-a-public-release)
- [Work folders](#work-folders)

## Start here

The engine is complete for a first release, and the old Scrapyard is converted to it in SY-Content. Run `git status -sb`
and `git log -6 --oneline` on `master`, here and in SY-Content.

**What comes next: [the wiki](#the-wiki)** for admins and authors. It has no plan yet.

**The builds on the Workshop are old.** The Unlisted test item of the core has `979c636`, and no later code was
uploaded. Since then a player can notice that 96 places are tried for a cluster, that trees are cleared, that a line by
`Offset` goes on without its first piece, and that a cluster is built at the best of four sites. For an author, `Yaw` on
a structure and the weight of a pool in a pool have changed. `<Pose>`, `Poses`, several numbers in `Yaw` and the warning
about a large loose grid in the ground are new.

**The converted mod was never uploaded,** not even as a test item. Hendrik saw it in two worlds that were made for a
tour, with the director off. Nobody has seen its signals, its datapads in play, or a client on a server with it. The
engine was tested for all of that with the example mod.

**Compare the next run** with the last results in the work folder `SY-Phase12-Part3-Work`: `Best1` of the content check,
and `Closing1` of the suite with `Closing1-FarPlanet` and `Closing1-DamagedTable`.

**In Hendrik's game folder** is the junction `Mods\Scrapyard` to `Content` in SY-Content. Of the test saves **SY11
Project Review Local** and **SY12 Themes** are left. The second is the first tour, with the vehicles as they were before
poses and yaws.

**The older documents** (plans, reviews, the roadmap and the notes in the order they were written) are in git at the tag
`docs-before-clean-up`, here and in SY-Content.

## The wiki

A wiki on GitHub for admins and authors, on when and where clusters appear, how long they stay, loot, signals, the
commands, the settings, and how content is written. It is done when it is published, when every element and attribute of
the schema and every command has an entry, and when its examples load without errors.

- **It gets its text from the two guides,** which are then no longer kept here, so that nothing stands twice.
  [Design.md](Design.md) and the notes link to the guides for everything that an author, an admin or a player sees. So
  these links have to lead to the wiki.
- **To decide in its plan:** a GitHub wiki is a git repository of its own (`<project>.wiki.git`). Its pages can be
  written there directly. Or they stay in this repository, are reviewed with the code, and a script or a GitHub Action
  publishes them.
- A unit test can hold the pages to the code: every name in `KnownNames` has an entry, and every XML example loads.
- `links.py` in the [archive](#work-folders), under `SY-Docs-Work`, checks every link and heading in both repositories.
  With `common.py` beside it, it runs from a folder in `Work`.

## For Hendrik to decide

Found while the documents were sorted. None of it is urgent.

- **Later clusters can belong to nobody without an error.** "Remove owner" on the admin screen deletes the founder of
  the faction, but the faction keeps the id. `OwnerCheck` looks only whether there is an id. A look whether the identity
  exists would find it.
- **A `/` hides a value in reports.** `ReportText.UnsafeSlash` takes a slash after a space or an accented letter for a
  path, so a label such as `Fuel / Water` shows as `[path withheld]`.
- **Wrong text about CDATA.** The loader says that only the last piece of a text split by a CDATA section would be read.
  The game's serializer joins both. Only a comment drops what is before it. The error refuses a datapad that would have
  worked.
- **An unknown planet in `Conditions` gives no warning.**
- **Pins of the example mod.** The truck and the wheelbarrow in the hangar stand 0.5 m over its floor and drop when they
  come. The wheelbarrow on the Farm's truck falls over. Should they stand lower?
- **The test world has trash removal on,** against the engine's own advice, and the suite ignores the warning.
- **Texts of the schema, the settings file and `/sy help`** use other words than the guides (dynamic for loose,
  footprint for box), and leave some things out: that a tick is 1/60 s, that the world has to be stopped before the
  settings file is changed, where the ids come from, what `here` means, which commands are for authors only. `placing`
  means one thing in `/sy director` and another in `/sy clusters`. The list is `findings-code.md` in `SY-Docs-Work`. It
  fits well with the wiki.
- **Comments in the code that are out of date:** `ClusterTracker.HasOwner` on `ResetOwnership`, `TableText` on what
  isn't saved, and `GridsCheck` on the box of a grid, which lies along the axes of the world and isn't turned with the
  grid.

## Open player checks

How to prepare a session is in the notes on [testing](notes/testing.md#preparing-a-session-with-a-player), and so are
the [checks](notes/testing.md#checks-with-a-player) that passed and may have to be repeated.

**With one player:**

- **A look at the converted content.** A world in the savannah with tipped Flatliners and parked vehicles facing both
  ways, for Hendrik to fly past. It isn't made yet.
- **Signals on the HUD:** the light HUD, first against third person, the name near the crosshair and the change from dot
  to arrow at the edges, with real markers. Also the distance at a marker against `/sy clusters` far from the origin.
- **Support of both kinds in Measure.** A build that touches a grid and the terrain never gave both counts on a stock
  client, so the refusal of Auto was only seen in the suite.
- **Cancelling a pick that is under way.** It needs a dedicated server where the reply takes long enough. Offline a pick
  is done at once.
- **The tool:** the chat alert at another resolution than 3440 × 1440, a grid paste with an empty clipboard and with a
  gamepad, and the fullest panel of Ground, which was only measured on a made-up canvas.
- **A clipboard that fails.** Nobody has seen the alert and the repeat. It needs a changed build.
- **A placement against its trace.** Turn debug on, let the director place a cluster, and compare what stands there with
  the lines of the world log.
- **In-game scripts and picks.** Measure a build with a programmable block that a removal rule names, with in-game
  scripts switched on. See whether the `Save()` of its script does harm and what it costs.
- **The cost of drawing** the panels, outlines, marks and signals (GPU time).
- **The schema in an editor.** `Scrapyard.xsd` was checked with two validators, never in the window of an XML editor.
  Look whether suggestions, descriptions and examples show.
- **A datapad at the size limit** of 900 bytes, in a container that a client sees on a dedicated server while other
  things change in it too. It has to arrive, and the later changes as well. Only the arithmetic says that it fits.

**With a second player.** None of this was ever seen with two players. It needs a set-up and a package that Hendrik
approves for it, on a dedicated server and in a world hosted by a player. The server on loopback stays private.
Simulated clients and loopback prove none of it.

- **Privacy.** That a command, its answer, a report, a notice, the clipboard and the panels reach only the one they are
  for, with one admin and one who isn't, and with two admins.
- **Two authors at once** with different parents, drafts and loot rules: replies, markers, cancelling and reconnecting
  don't mix. Hand the tool over from one to the other and see that the rights of the new holder count.
- **Rights** given and taken while connected, with something under way in each mode of the tool: immediate clean-up, a
  refusal, nothing written late, and new selections after the rights are back.
- **Signals.** One visits a cluster with a marker, the other stays away. The marker must be gone for the other one by
  the next pulse, also when signals were off during the visit. After a respawn without a reconnect new markers must
  come. The host's own display is a check of its own.
- **Ground on a guest** whose grids replicate independently: both modes (local and through the server), a build that
  moves while the preview is hidden, reconnect, private results and a real paste. Measure Inspect, adjustment and Copy
  up to the usable display, 30 times each, idle and with other work queued: the median, the 95th percentile and the
  worst, in ticks and milliseconds, with calls, bytes and frame gaps.
- **Loot on a guest:** delivery, privacy, markers, loss of rights and reconnect. Turn the wheel fast on a server below
  about 0.67 simulation speed. In a simulation a second throttled request waited 180 client updates for its timeout.
  Decide on a change after that.
- **Load:** a client over EOS, many players, real latency, and the largest signal message (4096 bytes) between two
  machines.

**Hendrik lacks the hardware for** a controller in the tool (cycling and the round block menu).

## Small open work

- **`processing-clears` can pass wrongly.** It asks a cleared block only for its number of items, which is 0 also for a
  block that lost an inventory. It should also see that the block has the inventories of the uncleared one, with their
  limits and constraints, and still takes an item.
- **Single updates of up to 22 ms** of the runner and the director aren't explained, also with nothing to do
  ([figures](Design.md#11-performance-budgets)). Time the same stretch around an empty body, to see whether the pauses
  are the game's.
- **Planning time** was not measured again since a job compares up to four sites. It takes 1031 terrain samples instead
  of 667 on average. A tick is still held to 500, so nothing points at a problem. Look at it in the next run that times
  planning.
- **Ground pins on a slope,** with wheels turned differently in the saved and the measured build, were never replayed
  with physics. The shift is known from the planner and the unit tests.
- **The case `loot-filled` spawns structures alone.** No case sends the cluster of a theme or of the director through
  the loot of the session.
- **A fourth mode of the tool** would touch about 13 files. Before one is built, give the clipboard one owner instead of
  eight lists of what to cancel, and put the cancelling in `ToolControls` in one place. For three modes it isn't worth
  it.

## Later features

Hendrik has approved none of these yet. The design is made for the first four.

- **[Datapad leads and deferred sites](Design.md#15-planned-datapad-leads-and-deferred-sites)** and **[starter
  help](Design.md#16-planned-starter-help).**
- **[Water, dug ground and the rest that isn't built](Design.md#12-not-built).**
- **A [public API](Design.md#13-extension-points) for other mods.**
- **Processing rules that switch a block off or disarm it,** instead of removing it. Hendrik may want them later.
- **The pivot and the axes of a piece in the outline of the tool.** Today an author has to measure a second build to see
  which way a piece faces.
- **Parked rovers in Ground.** Small movements of the suspension end a trial. What was tried and what a new attempt has
  to do is in the notes on [the authoring tool](notes/authoring.md#what-counts-as-movement). The recordings of the
  trials are kept for replay, see [the work folders](#work-folders).
- **A preview of processing in the tool,** put off by Hendrik until after the release. It would show on the aimed build
  what the processing rules remove and clear, without changing it. Decided for it:
  - A tracked spawn uses the full list of its structure. Other sets of rules are only for untracked builds.
  - Removal goes first. Only an inventory that is left is marked for clearing. Matches without an inventory are counted
    apart and explained when aimed at.

  All, Removals and Clears would filter one scan with its totals. Compare its prediction with the real processing of
  another copy of the prefab, also for `StripLegacyHelpers`, overlapping rules and blocks that no rule touches. Look
  into whether a removed helper cuts the last connection between two parts, with `Scrapyard Test Split` against a
  connected hangar. Mark possible splits, without foretelling where the parts end up and without changing the box or the
  pivot.

## Before a public release

- **The subtype of the tool.** Its `PhysicalGunObject` and `HandToolBase` share the subtype `myobjectbuilder_welder`.
  Check whether it collides with another mod's definitions, and whether another mod's tool is taken for ours or hidden.
  Look into a subtype of our own that keeps the grip in one hand, the movement and the view in first person, without an
  override of the animation controller that conflicts with others. It has to cover tools in saved inventories and
  toolbars, who sees the tool, and both load orders of the mods. No rename is planned yet.
- **The schema on the web.** Whether `Scrapyard.xsd` is hosted somewhere, so that content mods need no copy, is decided
  with the publishing. Hendrik wants nothing done about it until then.
- **The Workshop.** The release needs items of its own, separate from the test items, and Hendrik's approval for each
  upload. The converted mod has no item yet, and the tool for uploads takes only the core and the example so far.

## Work folders

The folders in `Work` hold what is still needed and no commit has. **Ask Hendrik before deleting any.** The evidence of
the finished phases was deleted.

- **`SY-Archive`** has all patches, scripts and written reports of that time. `PATCHES.md` says what each patch measured
  and which commit it applies to. The older archives, `CleanedCopies*.zip` and `DevServerProbes-2026-12-25.zip`, are in
  the folders they came from. A `README.txt` beside each explains it.
- `SY-Phase10-Work`: `Publisher`, the tool for uploads to the Workshop, and `Workshop`, from which its `PublishProbe.cs`
  takes the probe.
- `SY-Phase11-Work`: `Task13\Step4\Step4f`, the recordings of the parked rovers. Its scripts also read the three
  `rover-*.txt` and `Leader-Local\SY11 Leader Local\SANDBOX_0_0_0_.sbs` in `Step4d` beside it. And
  `Task10\Feedback\Publish-Feedback03.ps1`, the script around an upload.
- `SY-Phase11a-Work`: `Task7\site-search.patch` (it applies to `00d4f63`), and `Task4`, a world saved by an older build,
  to [load after a change of the table](notes/testing.md#a-world-saved-by-an-older-version).
- `SY-Phase12-Part2-Work`: `stage_tour.py`, `load.ps1` and `Tour.md`, to make a world to look at, and `make_trial.py`
  and `read_trial.py`, to try how pieces of track join.
- `SY-Phase12-Part3-Work`: `Best1` and the three `Closing1` with the scripts beside them, to compare the next runs with.
- `SY-Docs-Work`: `findings-code.md`, the list of [texts and comments](#for-hendrik-to-decide) to look at.
