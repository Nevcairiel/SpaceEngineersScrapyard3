# Phase 13: the wiki

**Goal:** the wiki on GitHub is where admins and authors read about Scrapyard. Its pages are in this repository, are
reviewed with the code and are published by a GitHub Action.

**Done when** the pages are published, every element and attribute of the schema, every setting and every command has an
entry, and the examples on the pages load without errors and warnings.

- [Decided](#decided)
- [Pages](#pages)
- [How it works](#how-it-works)
- [Task 1: publishing](#task-1-publishing)
- [Task 2: the reference](#task-2-the-reference)
- [Task 3: the pages for admins](#task-3-the-pages-for-admins)
- [Task 4: the pages for authors](#task-4-the-pages-for-authors)
- [Task 5: publish and close](#task-5-publish-and-close)
- [Not in this plan](#not-in-this-plan)

## Decided

Hendrik decided:

- The pages are in the folder `wiki` of this repository. A GitHub Action copies them into the wiki's repository.
- The outline under [Pages](#pages). The three pages of the reference are generated from the code.
- The two guides, `Admin-Guide.md` and `Content-XML.md`, go once their text is in the wiki.

Chosen here:

- **What is edited in the browser is overwritten** by the next publish. The wiki's own history keeps it.
- **The Action checks nothing but its own work.** The link check needs SY-Content, and the unit tests need the game's
  files. Both run here before a commit, as today.
- The repository is private, and so is its wiki.
- **A section named like its page loses its heading,** such as *Commands* on `Commands`. Its text follows the title, and
  links to it lead to the page. Eight pages have one.
- **The documents here and in SY-Content link to the pages in this repository,** not to the published wiki. So the link
  check covers them, and a reader sees the state that fits the code beside it.

## Pages

A page is a file in `wiki`, without subfolders. The file name is the title, with `-` for spaces.

| Page | Text from |
| --- | --- |
| `Home` | New: what Scrapyard is, where to begin as an admin and as an author, and the words that both guides explain at their start |
| `_Sidebar` | New: all pages in the four groups of the outline |
| `Install-and-set-up` | Admin: Install it, Set up the world |
| `Where-clusters-appear-and-how-long-they-stay` | Admin: Where and when clusters appear, How long clusters stay, Factions and block limits |
| `Signals` | Admin: Signals |
| `Settings` | Admin: The settings file, Change settings in chat, Repair the settings, Settings worth knowing |
| `Commands` | Admin: Commands, Place a cluster, List and repeat clusters, Remove a cluster, Read the director's status, Reports in the clipboard, Who can use the SY Authoring Tool |
| `Logs-and-messages` | Admin: Logs |
| `Start-a-content-mod` | Author: Start a content mod, Ids and other mods, Values that hold for many, Connect an editor |
| `Structures` | Author: Structures, Let a grid lie in several ways, What happens when a grid appears |
| `Pools-and-slots` | Author: Pools, Slots |
| `Themes` | Author: Themes |
| `Loot-and-datapads` | Author: Loot and datapads, Check loot rules |
| `Processing-rules` | Author: Processing rules |
| `Try-your-content` | Author: Try your content |
| `Measure-a-build` | Author: Measure an original build, Measure a wheeled vehicle, Preview a GroundOffset |
| `Content-elements` | Generated from `ContentSchema` and the examples of the XSD |
| `All-settings` | Generated from `SettingsCatalogue` |
| `All-commands` | Generated from `CommandCatalogue` |

- **The text is moved, not rewritten.** Only what the split makes necessary changes: links, "this guide", "below",
  heading levels, and one explanation of a word instead of two. The other headings keep their words, so that their
  anchors stay.
- `Commands` keeps its table of what each command is for, and `Settings` its advice. What a word or a value takes stands
  in the reference only.

## How it works

- **Links between pages** are written `[text](Structures.md#which-way-it-faces)`. They work in the repository and are
  checked there. The published page has them without `.md`, as the wiki needs them. A page links only to pages of the
  wiki and to other websites, never to the rest of this repository. The documents link to `../wiki/<page>.md#…`, and the
  readme of SY-Content to `blob/master/wiki/<page>.md`, as the link check follows only that form. A link to a whole page
  has no heading: the title isn't on the published page, so its anchor is missing there.
- **Each page starts with its title** as a heading of the first level, the same as its file name. The wiki shows the
  title by itself, so the published page leaves that line out. `_Sidebar` has no title.
- **`tools/Publish-Wiki.py <pages> <checkout of the wiki>`** makes the content of the checkout equal to the pages: it
  removes the `.md` files at its top that are no longer there and converts the rest. Nothing else is touched. It commits
  and pushes nothing. Code blocks and code in a line stay as they are.
- **`.github/workflows/wiki.yml`** runs on a push to `master` that changes `wiki/`, the script or itself, and by hand.
  It checks out `master`, not the commit of the run, so that a repeated old run can't bring old pages back. It checks
  out the wiki, runs the script, and commits and pushes if something changed. One run at a time. Its token gets
  `contents: write` and nothing else, so no secret is needed. The only foreign action is `actions/checkout`, pinned by
  its hash.

## Task 1: publishing

**Files:** `wiki/Home.md`, `wiki/_Sidebar.md`, `tools/Publish-Wiki.py`, `.github/workflows/wiki.yml`,
`tools/Check-Links.py`, `docs/Testing.md` (*Documents*).

1. `Home` and `_Sidebar` with the pages that exist, extended by the later tasks.
2. `Publish-Wiki.py` as above. It ends with an exit code other than 0, and before it changes anything, if the pages
   folder has no `Home.md`, the target is not a git checkout whose `origin` ends in `.wiki` or `.wiki.git`, a page's
   title doesn't fit its file name, or a link has a form it can't convert.
3. `Check-Links.py` also reports: a link from `wiki` to something outside of it, a link to the heading that is a page's
   title, a second heading with the same anchor as the title, `[[` outside of code (the wiki has its own meaning for
   it), a title that doesn't fit the file name, a page that the sidebar lacks, and two names that differ only in case.
4. The workflow.

**Check:** each new fault of `Check-Links.py` and each refusal of the script is provoked once in a copy. The script runs
against a clone of the wiki in the scratchpad: a page added, changed and removed, a link with and without a heading, a
link in a code block, and a second run that changes nothing.

Commit: `ci: publish the wiki from its folder`.

## Task 2: the reference

**Files:** `projects/ContentSchema` (a class for each page, and `Program.cs`), `CommandCatalogue.cs`, `Setting.cs`,
`SettingsTemplate.cs`, unit tests in `projects/ScrapyardUnitTests/Wiki`, `docs/notes/content.md` and
`docs/notes/commands.md`.

1. **The words of the commands.** Much in `CommandCatalogue` is shown nowhere yet, and some is only for us ("Use the
   key's XML type, units and limits from SettingsCatalogue"). Rewrite in the words of the admin guide: `Purpose`,
   `Effect`, the descriptions of the arguments, what holds if a group is left out (`CommandGroup.Default`), and
   `LexicalRules`, `Coordinates` and `Gps`. `CommandCatalogueTests` asserts some of these words and changes with them.
   `/sy help` stays as it is, letter for letter.
2. **Shared texts, no second copy.** What `EditorSchema` puts together for a value (what it takes, its limits, what
   holds without it) moves to a class that the page uses too. When a setting counts moves from `SettingsTemplate` to
   `Setting`. The XSD and the settings file stay the same, byte for byte.
3. **`Content-elements`:** first a table of all elements, then a section for each name. An element is described for each
   place it can stand in: its purpose, its limits, what happens without it and if it is wrong, its attributes in a
   table, its text, its children, and its example as a code block. The table has four columns, as the wiki is narrow:
   the name, what it is with its limits, what it takes, and if left out. What a mistake costs stands there only where it
   isn't what the element says.
   - Many of the 36 names take different things in different places. Places where all of that is the same, apart from
     the example, share one part with the first example. Else each gets a part of its own, such as *Slot in Theme*.
     **Each part is complete and names its places.** No text holds for several parts, so that nothing can be wrong for
     one of them.
   - A forbidden place has no part and is named nowhere. A forbidden attribute or child isn't in the part of that place.
     An attribute that is ignored there says so.
4. **`All-settings`:** a table for each group with key, description, default with its unit, what it accepts, when a
   change counts and which setting belongs to it.
5. **`All-commands`:** a section for each command in the order of `/sy help`: what it does, each form, its words and
   values, what holds if one is left out, whether it copies, and its examples. Before them the rules that hold for all.
6. **`dotnet run --project projects/ContentSchema -- --write`** writes the three pages with the XSD, `--check` compares.
   A comment after the title of each page says that it is generated and from what.

**Tests:**

- The three files are what the generator makes, byte for byte, with the cultures `en-US` and `de-DE`.
- From the finished text of the page, not from the generator's objects: every name in `KnownNames` has a section with
  each of its attributes and children that isn't forbidden, every key of `SettingsCatalogue` has a row with its default,
  and every command has a section with all its forms.
- **Each place of an element has its own facts.** Also from the finished text: each context in `ContentSchema.All` that
  isn't forbidden is named by exactly one part, and a forbidden one by none. The purpose, the limits, what happens
  without it and what a mistake costs are compared with the catalogue as whole lines, not by "contains", as some texts
  are the start of another. So are all cells of each attribute. The attributes and children of the part are exactly
  those that aren't forbidden there, and an ineffective one is marked as ignored.
- Every row of a table has as many cells as its head. Every `|` without a `\` counts as a border, also inside code, as
  GitHub splits the row before it reads the code.
- No `<` stands outside of code and unescaped, except in the comment, as GitHub drops what looks like a tag (`<id>`,
  `<Conditions />`).

**Check:** drop an attribute, a setting, a form and each of the two escapes on purpose, swap the texts of `Conditions`
in `Theme` and in `Slot` (they differ only in the element's own facts) and those of the attribute `Profile` of `Entry`
in `Pool` and in `Slot`, list the forbidden `Offset` of a `Line` in `Anchor`, and drop the mark of the ignored
`Required` on `Anchor`. Each has to fail a test. Compare the help lines, the XSD and the rendered settings file with
those of the commit before, as no test notices a change that `--write` has written too. Run the in-game suite once, as
mod code has changed.

Commits: `docs(commands): …` for the words, or `refactor` where code moves, and `feat(tools): make the reference of the
wiki from the code`.

## Task 3: the pages for admins

**Files:** six pages, `Home`, `_Sidebar`, `docs/Admin-Guide.md` (removed), all documents that link to it.

1. Move the text as in the table under [Pages](#pages). Link to `All-settings` and `All-commands` where the text says
   that the settings file or `/sy help` has the details.
2. Lead the links of `Design.md` and the notes to the pages, and the one in the author guide too.
3. Six links of the admin guide lead to the author guide. They are plain text until task 4.
4. Where the documents name the guide without a link, name the wiki or the page. A search for "guide" finds these, in
   `Design.md`, the notes, `CLAUDE.md` and the examples of the schema. Task 4 does the same for the author guide.
5. Delete the guide.

**Tests**, over all pages of the wiki: every code that starts with `/sy` names a command that exists, and every
`<Group>.<Name>` of a group of the settings is a setting that exists.

**Check:** a script in the scratchpad takes the guide from git and lists every paragraph, table row and list item that
is in no page word for word, without looking at links and line breaks. It also runs the other way, for text on the pages
of this task that no guide had. Every line of its output is explained in the report. A mistyped command and a mistyped
setting on a page fail on purpose. The link check.

Commit: `docs: move the admin guide to the wiki`.

## Task 4: the pages for authors

**Files:** eight pages, `Home`, `_Sidebar`, `docs/Content-XML.md` (removed), all documents that link to it, the readme
of SY-Content, `CLAUDE.md`.

1. The same as in task 3 for the author guide. Link to the section of `Content-elements` where a page introduces an
   element. The six places of task 3 become links again.
2. `CLAUDE.md`, *Documents*: what an author, an admin or a player sees is in `wiki`, and what a single element, setting
   or command takes is in the code, from which its reference is made too.
3. The readme of SY-Content: the fresh reader gets the pages for authors.

**Tests:** every `xml` block of the written pages is loaded as content, alone, and gives no error and no warning. No
warning is filtered out. The block is also held to the XSD. `Content-elements` isn't part of it, as
`CompleteContentTests` loads its examples as whole documents and `EditorSchemaTests` holds them to the XSD.

- A block with a whole manifest or content file is taken as it is. The two files of *Start a content mod* are loaded as
  one mod.
- A fragment gets what stands around it by the name of its first element: a definition gets the first element of a file,
  a `Slot` a theme, a `Pinned` a slot, and so on. A block with several elements side by side is loaded element by
  element if they can't stand together. The manifest around it has an `Owner`.
- **Something uses each definition,** as the loader warns about one that nothing names: a theme for a structure or a
  pool, a slot for a slot profile, a rule for a datapad set.
- What a fragment names and doesn't define (`Sheds`, `Cars`, `OtherMod/…`) comes from the test. Only what is named is
  added, as the rest would give warnings of its own.
- **The prefabs fit the examples:** `My Hangar` is static, as it has a `GroundOffset`, and the parent of a pin is large
  enough for its `Offset`.
- An opening tag alone, as in *Connect an editor*, gets its end.
- The game's own definitions (`<Definitions>`) are only checked to be XML.
- A first element that the test doesn't know fails it, so that no example is passed over. The test also counts the
  blocks it has loaded.

**Check:** a mistyped attribute, a wrong value and a new fragment of an unknown kind fail on purpose. The script of task
3 for this guide. The link check, and the tests of SY-Content.

Commits: `docs: move the author guide to the wiki` here, and one in SY-Content for its readme.

## Task 5: publish and close

1. Opus reviews tasks 1 to 4, each after its checks. Then Fable reviews the whole phase.
2. **Hendrik says when to push.** Both repositories are pushed together, and the Action runs for the first time.
3. Read the run's result, clone the wiki and compare it with a local run of the script.
4. Hendrik looks at the wiki in the browser: the sidebar, a link to a heading on another page, one from `Home`, and a
   table of the reference.
5. If the token may not write to the wiki, Hendrik chooses between a token of their own and publishing by hand.
6. Closing commit: this plan goes, the handoff loses the wiki and names what is next. *Before a public release* gets a
   point on making the wiki public.

## Not in this plan

- Making the wiki public, and hosting the schema on the web. Both belong to the public release.
- Pictures and other languages.
- New content for the guides. A mistake found on the way is corrected in a commit of its own.
