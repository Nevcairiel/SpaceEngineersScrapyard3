# The documentation clean-up: Plan

**26 December 2026 · Outline agreed with Hendrik on 24 December 2026.** Reviewed by Opus and Fable, twice each, findings worked in. Approved by Hendrik the same day.

**Goal:** Every fact about Scrapyard stands in one place, in a document that describes what is there now. What only
records how it came about is left to git.

**Architecture:** Only documents change. Each old document is read once, line by line. What still holds goes to its
one new place, and the rest is deleted. A ledger outside the repository says for every old section where it went.

**Spec:** this document.

## Why

| Documents | Lines | Words |
|---|---|---|
| SY `docs/plans`, 62 files, all of finished work except the roadmap | 28,843 | 271,551 |
| SY `docs`, 5 files, of which the notes have 100,685 words | 13,167 | 141,206 |
| SY-Content `docs/plans`, 2 files, finished | 1,021 | 12,072 |
| SY-Content `docs`, 3 files | 665 | 8,600 |

- **The notes mix two things.** Findings about the game, which are hard to get again, stand between run ids, hashes,
  review outcomes and checkpoints of single tasks. From Phase 10 on they are sorted by task, not by topic.
- **The same thing stands several times:** in the plan, in the notes, in the design and in the author guide. Not all of
  them were changed when the code was.
- **The roadmap has 82 points that are struck through** between 56 that are not, counted with the points below others.

## What it looks like afterwards

| Document | What is in it |
|---|---|
| `docs/Handoff.md` | State, next steps and **all open work**, short: the phases left, player checks, points to do before a release, the backlog. In place of the roadmap. Known limits and what Hendrik decided to leave stand with their topic in the notes, not here |
| `docs/Design.md` | Until now `Scrapyard-Reimplementation-Design.md`, renamed as Hendrik decided. Why the engine behaves as it does, and how it works inside. For what a user sees of it, it links to the guides. Brought to what is built. Its section numbers stay, as code comments name them |
| `docs/Content-XML.md` | All that is written for content authors. Moves to the wiki in Phase 13 |
| `docs/Admin-Guide.md` | New, from what the design and the notes have for server admins: game setup, the settings file and its recovery, commands, logs. Moves to the wiki too |
| `docs/Testing.md` | The rules for runs and for uploads, with their procedures, short, as it is read before each |
| `docs/notes/<topic>.md` | What was learned about the game and the code, by topic. In place of the one file of notes |
| `docs/plans/` | Only plans of work that is under way |
| SY-Content `docs/pieces.md`, `docs/themes.md` | What the mod is made of and why, with the lasting parts of the conversion's design |

**The topics:** `scripting` (what mod scripts may use, iterators, threads, frame order, clocks, script assemblies), `content` (loading, XML, schema, measuring prefabs), `planning` (terrain, sites, lines, ground height),
`grids` (creating, processing, physics, trees, splits, spawn protection), `tracking` (ownership, records, saves, storage),
`director`, `loot`, `signals` (HUD and network), `commands` (chat, settings, logging, diagnostics), `authoring` (measuring,
previews, Ground, Loot rules, the tool) and `testing` (runner, content check, far planet, test server). Each starts with a
list of its sections. *Faction* goes to `grids`, *Safe zones* to `planning`, *Game setup* to the admin guide and what the game does there to
`tracking`. *Gotchas from the reference
mods* and *Phase 11 Task 1 probe* are split between the topics.

## What stays and what goes

A sentence **stays** if it is one of these, and is still true:

1. **A fact about the game or Torch** that was read in its code or measured, with the type or member it was seen in. The
   game's version is named where the old text names it, once for a section or a file if all of it has the same. Where the old text has none, the new says so and doesn't guess.
2. **A measurement behind a value or a decision that still holds**, with the conditions it holds for, also if it was made on an earlier state. Then it says so. Without run id, commit or folder.
3. **A trap in our own code or tools**: what looks wrong but is meant, or breaks if it is changed.
4. **A decision of Hendrik's that still binds, with its reason,** and an idea that was tried and dropped, with why.
5. **Open work and a known limit,** also a gap in the tests with the reason it was left.
6. **A procedure that is still used** or will be needed again, such as the upload to the Workshop, the check of a world saved by an
   older version when the table changes, and how a probe in `tests/probes` is run and judged.
7. **What an author, an admin or a player sees or does,** wherever it stands today. It goes to its guide in the commit that takes it out of the old document.

It **goes** if it is a run id, a hash, a commit, a count of tests, the outcome of a review, a folder with evidence, the
steps or checkpoints of a finished task, or an earlier state of something that was changed since. It also goes if the design,
the author guide or the notes already say it, or if the code says it plainly where one would look. Then the one place that stays is the one a reader would look in first:

- what the engine does as an author, an admin or a player sees it → the guides, **and only there**, as Hendrik decided on 26 December 2026.
  An example: a static piece is always sunk 0.5 m under the lowest ground below it,
- why it does so, and how it works inside → the design, which links to the guide for the rest and so can't be read alone any more,
- how an author or an admin uses it → their guide,
- what a single element or setting takes → the code, which already writes it into `Scrapyard.xsd` and the settings file,
- what a command does, beyond what the command catalogue in the code says of it → the guide of whoever uses it: `/sy measure` is the author's,
  `/sy settings` the admin's. `/sy help` prints only the syntax,
- why the game forces it, or how the code gets there → the notes.

**Ready for the wiki.** Phase 13 moves what is written for authors and admins to a wiki, as Hendrik pointed out on 26 December 2026. It must not
stand twice then. So the two guides hold all of it and nothing else: no phases, no reasons from the engine's code, and no link that a
reader has to follow into the design or the notes. A guide may link to the other one. Those two link to a guide instead of repeating it, always to the file and a heading,
so that Phase 13 has only these links to turn. Whether the wiki's text is kept in this repository is decided in Phase 13. Either way
it takes the place of the guides here, and doesn't stand beside them. This clean-up collects and sorts
the text and takes out what confuses, but doesn't fill gaps, as Phase 13 writes it anew for its readers. The wiki's reference of all elements,
settings and commands comes from the code, so no document lists them here.

**The guides are only for their readers,** as Hendrik asked on the same day. An author has the mod and their own content, not this repository, and
has never heard of its history. So a guide has:

- no names of people, phases, tasks, plans, reviews, tests, commits, dates of changes, work folders or test worlds, and nothing on how something was before,
- no classes, files or tools of this repository. How the schema is regenerated goes to the notes. Files are named by where the reader finds them
  in the mod,
- no term that isn't explained where it is first used, and no limit or warning without what to do about it, or that nothing helps,
- no example that needs a file the reader may not have. What the guide takes from the example mod stands in it in full.

**One exception:** what is kept in `Work` stays named in the handoff, with its purpose.

**In doubt it stays.** The tag below keeps the old text, but nobody looks there for what they don't know of.

What "read in the source", "tested automatically" or "seen by a player" says about a fact stays with it.

## Global constraints

- No code, content or test changes, except comments and READMEs that link into documents. If a document turns out to be right
  and the code wrong, that is a finding for Hendrik, not a fix here.
- A claim that two documents make differently is checked in the code, and the ledger says which one was right.
- Nothing personal, no paths of this machine, line endings LF, relative links within a repository.
- Commits are of type `docs`. After each commit every link in both repositories leads somewhere, so a section and the links to
  it move in the same commit. Links that start in a file under `docs/plans` don't count from the start of Task 3, as those files go.
- The ledger, the link check and the lists of findings are in a new work folder `SY-Docs-Work`. They aren't committed.

## Review focus

1. Something that is true and hard to find again was lost: a game finding, a measured value, a decision.
2. A sentence was shortened until it says something else, or lost the condition it holds for.
3. Something outdated was kept as if it were current.
4. Open work or a player check was dropped as finished.
5. A link, or a name in a document, leads nowhere.
6. Something for authors or admins still stands outside their guides, so that Phase 13 would double it.
7. A guide still has something internal to the project, or something its reader can't understand from the guide alone.

## Tasks

Task 2 is the first of the reading, as what it finds goes into the documents of Tasks 3 to 5.

### Task 1: Tag, ledger and link check

- [ ] Tag both repositories `docs-before-clean-up` at the commit of this plan, with a message that says what it is for.
- [ ] `ledger.py` lists every section of every document in both repositories with its words, as a table with the columns
  *where it went* and *why*. It fails while a row has none. A section over 500 words has a row for each paragraph, table and top
  point, and the roadmap one for each point. A row that says *stands already in …* or *the code says it* quotes the words there, and
  `ledger.py` finds the quote in the documents or the code each time it runs, so also after a later task has rewritten that place.
- [ ] `names.py` lists each name in backticks, and each figure with a unit, of the old documents that stands in no document any more. Run IDs,
  hashes and folders are left out, and for the plans also names that stand in our own code. Each entry says where it stood. The list is looked through by topic: each entry was dropped by a rule or comes back.
- [ ] `links.py` checks every relative link and anchor in both repositories, and links from one repository to the other. It also lists
  names without a link: sections in italics, *the handoff*, *the plan*, and work folders. Run it on
  the state as it is and note what is broken already.

### Task 2: Read the finished plans and the roadmap

- [ ] I read the roadmap's struck points first. What they decide and what they settle becomes a list that every agent below gets, so that none
  brings back as open what an old plan left open and a later phase closed.
- [ ] I read two of the plans in full myself, one with a list of tests that were left out. An agent reads the same two, and what it misses shows how the
  others have to be asked.
- [ ] Agents read the 61 finished files, all but the roadmap, and the two of SY-Content, in batches by phase.
  Each gets the rules above and the headings of the current design, notes and author guide, and searches these for what it finds. It returns only what stays by the rules and **stands
  nowhere else**, with its conditions, the file and line it is from, whether the code still agrees, and the topic it belongs to. For every row of the ledger of its files it also says *stays*,
  *stands already in …* or the rule by which it goes.
- [ ] I check each returned point against the code or the document it should be in before it counts, and enter it in the ledger.

### Task 3: The notes by topic

- [ ] One commit for each of the eleven topics. It writes the topic's file from its sections in the old notes and the points of Task 2,
  takes those sections out of the old file, and corrects the links to them.
- [ ] Each kept statement about our own code is checked in the code, above all where a heading with a phase or task said that it was a state of that time.
- [ ] A sentence that has no source in the old text is entered in a list, `new.md`, with what it was checked against. The reviewer checks all of them. This
  holds for the guides and the design too.
- [ ] What is still open in the notes, at most 27 places by a first count, goes to the handoff in the commit that takes it out of the notes. Each is
  checked first whether it was closed since.
- [ ] With the last topic the old file is empty and is deleted.

### Task 4: The design and the two guides

- [ ] Rename the design to `docs/Design.md` in a commit of its own, with all links to it in both repositories, so that git follows it.
- [ ] The design says what is built. Read it section by section against the code. What it says of phases, tasks and "as built"
  becomes plain present. Sections 11 (mapping the old content) and 12 (left to the builder) keep only what is still ahead, such as
  the water mod.
- [ ] The author guide takes in what the design and the notes say on how to write content. So does what an element makes the engine do, as far as an author can see it. The design keeps the reasons and the inner
  workings. This concerns most of §4 and parts of §5 to §8a.
- [ ] The admin guide, by the same rules, is written from design §9 and the notes on settings, commands, logs and game setup. It also
  says when and where clusters appear, how long they live, and what signals show, from design §5 and §8.
- [ ] Two readers who know Space Engineers modding but nothing of this project each read one guide. They are agents started in an empty folder outside the
  project, without its `CLAUDE.md`, memory and repository. They get only what a real reader has: the guide, with the output of `/sy help`, and `Scrapyard.xsd` for an author or the
  settings file as it is created for an admin, taken from the code by a throwaway test. They list
  every sentence that is internal, unclear or needs something they don't have. Each is corrected or moved, then a new reader checks again. What
  they find in the schema, the settings file and `/sy help` is code, so what is found there goes to Hendrik as a list.
- [ ] What these and the notes say stands in one of them, by the rule above. `CLAUDE.md` names the guides and what goes where.

### Task 5: The open work

- [ ] The upload to the Workshop, which `Testing.md` takes from the plan of Phase 10, stands in `Testing.md` itself, with what must not be
  repeated after a timeout and what an empty id file means.
- [ ] `Handoff.md` has what came from the notes in Task 3 and takes in the open points of the roadmap, its phases left (13) and later features, the backlog, the
  two-player checks from the acceptance plan of Phase 11. With its own open checks and the kept work folders that is all it holds. Each of the 56 points says what it is about without
  its phase or task, and is checked in the code whether it still is open. The entry for Phase 13 says that the design
  now depends on the guides.
- [ ] Known limits, and points on which Hendrik said "leave it", go to their topic in the notes with the reason, under a heading
  *Left on purpose*, so nobody proposes them again without news.

### Task 6: Delete the plans, change the rules

- [ ] First what still leads there: the READMEs of `tests/authoring` and of the input and ground probes in `tests/probes` get what
  they take from a plan, the acceptance criteria above all, or lead to the notes. In SY-Content the links to the roadmap and to the design
  of the poses are corrected.
- [ ] Delete all finished plans and the roadmap, and both handoffs of Phase 11.
- [ ] `CLAUDE.md`: a plan is deleted in its closing commit. What was learned goes to the notes with the change it belongs to, the
  results with run ids and the outcome of the reviews into the message of the closing commit. The notes are by topic and hold no
  history. The handoff has all open work, the backlog too, and no known limits. It
  also names the tag, where the old documents can be read. *Refresh the roadmap* at the close of a phase goes.

### Task 7: SY-Content

- [ ] The lasting parts of the conversion's design go into `pieces.md`, `themes.md` and the README: how old groups became
  themes, what was changed on purpose, how the mod is checked. The design and both plans are deleted.
- [ ] *For part 2* and *For part 3* become what holds now. Links into SY lead to their new places, and
  `tools/accepted.txt` names no design that is gone. The Python tests run, as one reads the README.

### Checks for each task

- `links.py` finds nothing broken, `ledger.py` no row without a place in the documents done so far, and after Task 7 in none.
- `git diff --stat` shows only documents, READMEs and comments. The unit tests of SY run once at the end.
- **A sample against loss,** drawn by a fixed seed and weighted by words: 80 rows of the ledger from the old notes, 40 from the design, the
  guide and the roadmap, 40 from the plans. Each is found again with its conditions, or a rule above says why it went. The reviewer draws a
  sample of their own from the plans. Of the old notes and the roadmap's struck points they read after Task 3 every row that went, and of the design, the old author guide and the
  roadmap's open points after Task 7.

### Closing

An Opus review after Task 3 and one after Task 7, each over what is done by then. Then Fable's closing review, then the work folders. After them one `docs`
commit deletes this plan by the new rule, with the results in its message.

### After Fable's review: the work folders

They hold about 6.8 GB of evidence. Hendrik agreed on 25 December 2026 to remove it with this clean-up. It can't be undone, so it comes last.

- [ ] As at both earlier clean-ups, what no commit holds is archived first: the changed files in the 29 copies that are left in `SY-Phase11-Work`, about 30 by a first
  count, and all patches and scripts of measurements. These are small and stay. A list in the
  archive says of each patch what it measured and which commit it applies to, taken from the old documents by the tag. The handoff names only the archive.
- [ ] List each folder with its size and whether something still open needs it. **These stay** by what is known today:
  - `Publisher` in `SY-Phase10-Work`, the tool for uploads
  - in `SY-Phase11a-Work`, `Task7\site-search.patch` and the world of Phase 10 in `Task4` (11 MB)
  - `Task13\Step4\Step4f` of `SY-Phase11-Work` (258 MB), the captures of parked rovers that the backlog wants for replay, with their
    scripts and `Instrumentation.diff`
  - the `CleanedCopies` archives and `DevServerProbes-2026-12-25.zip` (34 MB together), which hold what no commit has
  - `Best1` and `Closing1*` with the scripts beside them in `SY-Phase12-Part3-Work`, to compare the next runs with
- [ ] Ask Hendrik with the exact list. Delete only what they approve then. The README of `tests/authoring` names no folder that is gone.

## What it should come to

Estimated from a look at each kind of section, not counted: about 60,000 to 80,000 words instead of 433,000. It is no aim of its own:
if more has to stay by the rules, it stays.
