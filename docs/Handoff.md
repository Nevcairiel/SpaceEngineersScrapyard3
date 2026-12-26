# Scrapyard handoff

The state, the next step and all open work. What was decided to stay as it is stands in the [notes](notes) under *Left
on purpose* of its topic. The rules are in [CLAUDE.md](../CLAUDE.md), how to run tests and uploads in
[Testing.md](Testing.md).

- [Start here](#start-here)
- [The wiki](#the-wiki)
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
about a large dynamic grid in the ground are new.

**The converted mod was never uploaded,** not even as a test item. Hendrik saw it in two worlds that were made for a
tour, with the director off. Nobody has seen its signals, its datapads in play, or a client on a server with it. The
engine was tested for all of that with the example mod.

**The results of the last full content check** are in the folder `check` of SY-Content, which git ignores. Compare the
next run with them.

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
- `tools/Check-Links.py` checks every link and heading in both repositories.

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
  upload. The converted mod has no item yet. The
  [upload tool](../projects/WorkshopUpload/README.md) can only make Unlisted ones.

## Work folders

Only **`SY-Archive`** is left in `Work`. It has the patches, scripts and written reports of the finished phases, and the
recordings of the parked rovers. Its `README.txt` explains each archive, and `PATCHES.md` says what each patch measured
and which commit it applies to.
