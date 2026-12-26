# Ground multiplayer probe

This is a disposable measurement mod for a dedicated server and a stock
admin guest. It never writes the clipboard or alters the selected grids.
It stops at validated display data and records simulated writes. There
is no rendered Ground HUD. The normal mod has no dependency on this folder.

## Build and evidence

Run `python tests/probes/ScrapyardGroundProbe/stage.py <new-external-path>`
from the checkout. The script takes the planner and game adapters from
the current commit and the probe files from this directory. It records
the base commit, input hashes, generated suite hashes and package hashes.
Only the generated ScrapyardSignalProbe directory is a package. Build
`projects/ProbeBuild` from the generated Suite directory to check it
with the installed game assemblies and MDK analyzers.

Run the suite from the generated Suite directory on the isolated dev
server as [Testing.md](../../../docs/Testing.md) says. Preserve the
previous test storage, collect both reports and the current log ranges,
then restore the normal mod links and verify shutdown. The in-game loop
uses one real planet on both sides and substitutes a map site for live
timing. The separate live-selection case checks real wheels, split and
close. These runs cannot measure network delay or a stock client's map.

## Stock guest

Use the approved Unlisted test item only after separate authorization
of the exact manifest. Check both downloads. Use a disposable loopback
world with EarthLike as the largest body and a smaller planet or moon.
Use a normal EarthLike radius with a 5 m sampling step. Keep the four
stationary test groups nearby and replicated. Give exactly one main grid
in each group the name GP Silo, GP Bridge, GP Dirt or GP Deck. Use a
parked rover on terrain and another on a solid deck. Each fixture needs
a clear ray down to its top. Use a static silo and bridge, and two
dynamic rovers with one to eight single-block wheel grids each. The
group limit is 64 grids. Every wheel must have confirmed support on the
same planet for Dirt and the same grid for Deck. Gaps and unresolved
or mixed contacts invalidate the fixture. The server pins one fixture
ID and ray per tick before timing and uses the first Inspect pose as
the motion reference. These are live groups with default settings.

- `/sg map` runs the map, offset, failure and high-load cases.
- `/sg quick` exercises all four live fixtures and arms once, idle and loaded.
- `/sg timing` runs the cold set and thirty warm sets. Keep the grids still.
- `/sg run` combines map and timing in one run.
- `/sg cancel` abandons the current run. Start again for a new selection.

Run map first, then quick before timing. Use the same four groups in
the same world for quick and timing. Require a clean quick run with
all 256 actions and 64 server surveys before starting the longer test.
Allow at least 30 minutes for timing. No partial run can be resumed.
Record any visible hitch. Check movement, a missing grid, cancellation
and a reconnect separately. Stop on lost access or binding. Discard
partial runs. Pose limits relative to the captured pose are 2 cm and
0.00175 for each unit-vector difference (about 0.1 degrees). Copy also
requires the same discrete outcome, a bottom within 2 cm and a slope
within 0.1 degrees. A mismatch withholds the simulated write and fails
the measurement. The replacement and explicit second press are tested
in the sink tests, outside the timing sequence.

## Read the logs

Filter both logs for SYGround. Match the run GUID and compare the server
and guest records. Rows 0-19 cover both bodies. Rows 20-21 use synthetic
surfaces. Rows 22 and 28 run the near-limit fit alone and alongside
server planner work. Rows 23-24 must straddle the real small-grid limit.
Rows 25-27 must fall back to B before any guest result is shown.
The idle frame control precedes row 22. Check the per-frame peak, map
digests, independent heading diagnostics and errors. Row 28 reports
companion jobs during guest sampling separately from overlap with the
untimed server reference. Check that overlap equals fitTicks. The
companion is a synthetic planner load. A witness mismatch includes
coordinate bits and distances. A digest prefix shows only the first
four pairs. On failure check the guest game log and server Keen log
for the run ID, side, stage and binding or timeout details.

Live rows start at 29. A samples afresh, B retains the fit, C sends the
fit and D sends geometry and a sampling frame. Each row has Inspect,
three raises, three lowers and Copy. The guest timer stops before a
separate reference check. For local adjustments, timed network bytes
are zero. The server has reserved the seven competing fits before
dispatch and drains them at the untimed barrier. Each has 529 points
plus two setup queries and takes three updates. The reference checks
and queue work have separate server records.

## Validate and score

Run these commands from this directory. Substitute actual log paths and
the GUIDs from the corresponding guest completion lines.

```text
python -B -m unittest test_analyze
python -B analyze.py guest.log server.log QUICK_GUID --quick-only
python -B analyze.py guest.log server.log TIMING_GUID --quick-run QUICK_GUID
```

If the quick logs are separate, add `--quick-guest earlier-guest.log` and
`--quick-server earlier-server.log` to the last command. The analyzer
checks Inspect and Copy surveys against each other and across runs. The
timing report lists cold time, warm median, nearest-rank p95 and maximum
in ticks and milliseconds, timed bytes and terrain calls. The adjustment
comparisons pool 180 warm pairs per fixture and load. A faster action must
save at least one median update and at least 1000/60 minus 2 ms. The
allowance never excuses a worse p95 tick count. B must also have no median
regression beyond the same allowance and must eliminate repeated terrain
work. The order below was set before the measurement and is what
`analyze.py` does:

1. B is compared with A. In each fixture, action and load its median
   saving is at least 0 ticks and at least -2 ms, and it asks the terrain
   less often over the whole sequence. If A is invalid there is no
   verdict. If B fails, A stays and C and D are out, as both fall back
   to B.
2. C must win the adjustments against B. D must win them against B, and
   Inspect against C if C qualified, otherwise against B.
3. A win is a median saving of at least one tick and of at least
   1000/60 minus 2 ms in the same fixture, in at least three of the four
   fixtures, idle and loaded each by itself. Half a tick is never
   rounded up.
4. An arm is out if its p95 is higher in ticks, or higher by more than
   2 ms, in any fixture, action or load, against A or against the arm it
   is compared with.
5. Of those that qualify, D goes before C and C before B.

The first round is a cold start and is left out of the pairs. The 2 ms
are about 12 % of an update. Without them jitter of 0.02 ms decided.
An adjustment under load is about 21 updates faster by design, as it
goes past the queue, so always read the idle result beside it.

Use the verdict as a timing candidate only. Check parity, lifecycle,
Copy safety and visible hitches separately. Same-machine tests leave
other CPUs and runtimes untested.
