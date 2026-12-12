# Handoff in the middle of phase 8 (the director)

Written in the night to 2026-12-12, after task 3 of ten. For whoever goes on with phase 8
tomorrow, in a new session, without this one's memory. It does not replace
`2026-12-11-phase-7-handoff.md`: that one stays the handoff for the code to build on and
for how the work is done (its section 7). This one says where the phase stands, what was
decided on the way, and what is next. It is deleted, or folded into the handoff for phase
9, when the phase ends (plan, task 10).

## 1. Where things stand

The plan is `2026-12-11-phase-8-director.md`. It was changed several times on the way; the
file is the truth, not anyone's memory of it.

| Task | State |
|---|---|
| 1 Spike: the game's side of the director | done, committed (`3b7c7c7`) |
| 2 A loose parent is held until its pinned pieces are in | done, committed (`f530c32`) |
| 3 Settings, the world's interfaces, travel records | done, committed in the night; see section 2 for what its review did not cover |
| 4 A site: the theme, the ring, the checks | done, committed on 2026-12-12; its review changed task 5 in the plan (a candidate is taken to the ground before it is checked) |
| 5 The placement job | **next**, not started |
| 6 The director | not started |
| 7 The director in the game | not started |
| 8 Saved with the world | not started |
| 9 The command, and the run by hand | not started |
| 10 The documents, the handoff, the phase review | not started |

Beside the tasks, on `master`: `f92d9ec` (the example content's `Loose` profile from 15° to
12°, with the recorded plans re-recorded) and `f74517e` (notes on the truck that breaks).
Nothing is pushed.

Checks as last run: `dotnet test Scrapyard.sln`, 1877 passed, 0 failed, with task 3 as
committed. The suite in the game (`powershell -File tools\Run-Tests.ps1 -TimeoutSeconds 590`)
last ran after task 2 and the slope change: 25 of 25, `RESULT: passed`. Task 3 is engine
code that nothing in the mod uses yet, so the suite was not run for it.

## 2. What task 3 left

All under `Engine/Directing`, pure, with unit tests under
`projects/ScrapyardUnitTests/Directing`. Nothing in the running mod uses it yet.

- `DirectorSettings`: the 16 values of the plan's table as defaults in code. No file is
  read; the settings file is phase 11. `Warnings()` checks `AreaRadius < MaxSpawnDistance`
  only.
- `IDirectorWorld`, `PlayerState`, `PlanetGround`: how the director asks for players and
  planets. Players are known by **identity id** (Hendrik's decision), with the name for
  the status. The game's side is task 7; tasks 4 to 6 use fakes.
- `PlayerTravel`, `Travel`: the record of a player; `AlongSurface`, `FarEnough`, `Note`.
- `TravelText`: the records as text and back (`scrapyard-travel|1`). Writing it into the
  world variable `Scrapyard.Travel` is task 8.

Changed after the independent review, with Hendrik's agreement:

- **The heading adds up slow travel.** `Note` measured the way since the last evaluation,
  so a player under 50 m per evaluation (3.3 m/s, a player on foot) never had a direction.
  Now the record has `From`, where the way of the next heading starts; it moves only when
  the level way from it reaches `TravelSeen`. A kept heading is made level again at every
  note.
- `FarEnough` takes a travel point at the planet's centre, or a radius not above 0, as far
  enough, instead of holding the player for ever.

**Not covered:** these two changes were read by the main model and their tests run; the
independent reader saw the task before them, not after. And Hendrik's word for the commit
was "write a hand-off for the night before committing and sleeping", given before the
changes were built; he has not seen them.

## 3. What the later tasks have to mind

From the review of task 3; none of it is built, and none of it is in the plan's text of
those tasks yet. **Whoever briefs a task reads its point here first.**

- Task 4, `CandidateRing.Centre`: takes the heading as given. `Note` keeps it level at the
  player's place, so the ring need not level it again; a zero heading means none.
- Task 6, the director:
  - `Note` wants a unit `up`. A longer or zero vector gives a wrong heading without a sign.
  - A player who is not alive has a position that means nothing (zero in the respawn
    screen). Their travel point is taken from `Last`, never from `PlayerState.Position`.
  - `RunIntervalTicks` of 0 would divide by zero where the run is "every so many ticks".
    Guard it there; the warnings for an edited settings file are phase 11.
  - `InFlight` on the record repeats what the director's job list knows. Both are kept in
    step on every way out: an outcome, a job that throws, `Unload`.
  - `TravelText.Write` refuses nothing, `Read` refuses an identity id twice. Two records
    of one id written would lose every record at the next load.
- Tasks 6 and 8, **a question for Hendrik, not asked yet:** records are never dropped.
  Every identity ever seen keeps a line of 60 to 100 characters in `Scrapyard.Travel`. To
  prune later, the text needs a last-seen field or the world a way to say that an identity
  is gone. Ask when task 8 is briefed; adding a field after the format is out raises
  `Version`.
- Task 9, the status: "travelled 4210 of 6000 m" has to handle a record without a point or
  on another planet itself; `AlongSurface` gives a number for anything.
- Task 10, the roadmap's *Found in phase 8*: it is begun (the truck, below). To add: for
  phase 11, `DirectorSettings` into the settings file and the checks `Warnings()` lacks
  (an interval of 0, a chance outside 0 to 1, a nearest distance over the farthest, a
  trigger not above 0, negative counts; the text of a warning should name the values).

## 4. Decisions on the way, and who took them

Hendrik:

- A pinned piece on a loose parent: the parent is held (task 2).
- Site checks beyond players, grids, safe zones and clusters: none now, `ISiteCheck` is the
  place for more.
- The command: `/sy director` and `/sy director on|off`.
- Players by identity id, not Steam id.
- The `Loose` profile of the example content at 12°, in a commit of its own.
- The heading adds up slow travel (section 2).
- The steep-site case is run again and its cause looked for once more, whatever the
  profile says. It is in the roadmap under phase 12, with the open point on spawn
  protection. Whether to do it earlier as a spike of its own was offered and not answered.

Left as they are, by the main model, told to Hendrik and not objected to:

- `TravelText` has its own copies of the small number and field helpers that are private
  in `TableText`.
- `Read` takes a few forms `Write` never makes (`+42`, `042`, `1e5`), as `TableText` does.

## 5. The truck on the steep site

The first truck set down on the 14.3° site of the test world is struck in the tick the
planet's collision appears, breaks, and digs the ground; later trucks there lie in the hole
and stay whole. No variant avoided it. **Why it is struck is not established.** All of it is
in the notes, *Why only the first truck there breaks*, and the roadmap entry says what to
run next time. The throw-away cases of the investigation are not in the repository.

Also open from there, for Hendrik, in the example content: the Farm's wheelbarrow still
lies at 43.3°.

## 6. How the work went, beyond the phase 7 handoff's section 7

- `CLAUDE.md` of the project holds: the main model plans, briefs and reviews; an Opus agent
  builds each task; findings go back to that agent; Hendrik approves, then the commit.
- **A review by the main model is not an independent one.** Task 3 went to Hendrik as
  "nothing to send back" after the main model's own read. He asked for an independent
  review; a reader who had not written the plan, given the files and not the conclusion,
  found the heading and the `FarEnough` cases. From task 4 on: the main model's read, then
  an independent reader, then Hendrik.
- A question of Hendrik's is not an approval. "Can we commit now?" was one, and was taken
  for the other once.
- Changes that are not the task's go in commits of their own (the slope, the notes on the
  truck, the roadmap entry).
- The research claim that C# 6 code cannot call a method with an `in` parameter was wrong:
  the language version limits what the mod writes, not which members of the game it calls
  (notes, *What the language version limits*).

## 7. Next

1. Brief an Opus agent for task 4 from the plan, with section 3's point on the ring.
2. Review it, have it reviewed independently, bring it to Hendrik.
3. Tasks 5 and 6 the same way; task 7 is the first that runs in the game.
