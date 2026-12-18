# Phase 11, Task 13 — Ground probe timing and diagnostics

Proposed amendment, 18 December 2026. Start from master `1de8de8`
and the uncommitted probe frozen in `Build174806/Inputs`. Follow the
[working agreement](2026-12-15-phase-11-handoff.md#working-agreement).
Only the timing decision and diagnostics below amend the
[probe plan](2026-12-18-phase-11-task-13-ground-probe.md).
Keep the four arms, production Ground design, packet limits, server
authority and simulated clipboard unchanged.

## Why revise the probe

The first stock guest run on EarthLike and the Moon matched all 218
server results. Only the three injected map failures fell back. All 20
independently derived frames produced matching terrain digests. Hendrik
reported no noticeable stutter. The largest frame interval was 30.17 ms
during the first near-limit fit, versus 17.81 ms in the idle control.
The largest measured sampling slice during that fit was 0.28 ms.
This does not establish the cause of the long interval or a speed win.

The old analyzer rejects B if even one group has a slightly slower
median or p95 in milliseconds. That also eliminates C and D. With
±0.02 ms of synthetic jitter it selected A in all ten trials even
though the update counts were unchanged. It also missed a saving of
exactly 1/60 s because it required 16.7 ms. In the actual map run, all
19 Copy actions at sites 1–19 took two updates and ranged from 33.28
to 33.72 ms. These are observations from one PC, not timing comparisons
between arms.

Evidence lives under `../SY-Phase11-Work/Task13/GuestProbe/Build174806`
relative to the checkout. See `tie-check.py`, `tie-check.log` and
`StockMap-88d328ac-f4d8-4ff8-92a0-747c62af61b1`. Freeze this baseline.

## Score the live run

Change `tests/probes/ScrapyardGroundProbe/analyze.py` and add a committed
Python regression test beside it. Use both measurements the guest logs.
Count actual update boundaries from dispatch to usable result. A local
answer in the dispatch update takes zero. Parse milliseconds as exact
decimals at the logged precision. Compare a one-update saving using
`60 × (saved_ms + 2) >= 1000` to avoid rounding the nominal update.

Use a **2 ms allowance** for clock variation. This is a proposed policy
for this trial, chosen before collecting the live comparison. It covers
the observed sub-update variation with room to spare and is about 12%
of a nominal update. It cannot excuse an extra update in a tested median
or p95. Report raw differences even when they fall within the allowance.

- Validate one run ID, a clean completion and the entire scheduled live
  set of 7,936 actions. Reject missing, duplicated, reordered or invalid
  records, including missing or nonintegral tick counts, negative times,
  nonfinite numbers and invalid counters. Check fixture, arm, load,
  step and offset pairing. Keep the existing queue, failure, fallback
  and terrain-call checks. Never combine partial runs. Keep map-only
  and quick runs out of the decision.
- For each fixture and load, pair by warm repetition and step. Score
  Inspect and Copy separately with 30 pairs each. Pool the six matching
  adjustment steps into 180 pairs and also report each step. Exclude
  the first rotation from latency comparisons. Report cold, median,
  nearest-rank p95 and worst in both units, bytes and terrain calls.
- Savings are comparator minus candidate. Take the median of the
  paired differences separately for ticks and milliseconds. For tails
  compare the two distributions' p95s separately in each unit. For every
  required comparison, reject a higher p95 tick count or a p95 elapsed
  increase **over 2 ms** in any fixture, action or load.
- B must retain its query savings and have median savings of at least
  zero ticks and at least −2 ms in every group against A. If A is
  invalid, give no verdict. If B fails, keep A.
- A required one-update win needs median savings of **at least one
  tick and at least 1000/60 − 2 ms** in the same fixture. Never round
  a half-tick median up. Require three of four fixtures separately at
  idle and under load, for each required action. C must win adjustments
  over B. D must win adjustments over B and Inspect over C if C qualifies,
  otherwise Inspect over B. Keep all tail comparisons against A and
  each named comparator. Prefer D, then C, then B among qualifiers.
- Print the failing group, comparator and reason for each exclusion.
  Separate a timing candidate from approval. Parity, lifecycle, Copy
  safety, hitches and complete coverage still need independent checks.
  A loaded local step bypasses 21 updates of queue work by design.
  Show its idle result alongside it.

## Make failures diagnosable

Keep changes in the disposable probe. Use the existing logs and wire
layout. Include the run, side, row, step, arm and stage where available.
Capture details on the failure path, before clearing state. Avoid
per-update logging, Steam IDs and extra terrain calls. Show the player
a short reason and tell them which log to check.

1. In `Trial.cs` and `Guest.cs`, distinguish missing provider, wrong
   step, inconclusive witnesses and a surface mismatch. For the first
   mismatching witness, record its index, query, expected and actual
   coordinate bits, signed radial difference and 3D separation in
   metres. Preserve the immediate B fallback with no invalid preview.
   Label the four-pair replay as a prefix. A digest mismatch elsewhere
   does not identify a particular failing sample.
2. In `Fixtures.cs`, `Session.cs`, `Guest.cs` and `Host.cs`, distinguish
   access loss, timeout, missing target, membership or mapping change,
   motion, missing wheel cell and lost support. Identify the affected
   fixture and grid role. For pose failures record the observed error
   and limit for translation, forward or up, including the original
   per-run pose and wheel hub checks. Retain the 2 cm and 0.00175
   tolerances, the 600-tick deadline, cleanup and stale-write guards.
   Report server and guest waits separately. Give a local admin-only
   command explanation on denial.
3. Validate map prerequisites before Ready for map and combined runs.
   Require two distinct radii and a 5 m step on the large body. Leave
   timing-only and quick runs independent of the second body. Explain
   failed fixture selection, the 64-member and eight-marker limits and
   any unsupported wheel evidence. Never silently omit evidence to fit.
   Preserve one full snapshot and at most one wheel survey per tick.
   In both quick and timing runs, verify the expected fixture on every
   Inspect and Copy refresh using the existing snapshot and survey.
   Record fixture, pinned grid, static or dynamic state, total wheels,
   marks and support counts. Use stationary static silo and bridge
   fixtures and two dynamic rovers. For each rover require a stable,
   nonzero wheel count and a confirmed hit per wheel, all on the intended
   terrain or deck respectively. Reject gaps, mixed or missing hits and
   changed support identity. Correlate evidence with the run and row,
   write it outside timing and reject missing or invalid evidence before
   scoring. Compare the quick and timing fixtures in the same world.
4. Keep rows 22 and 28 comparable. Row 28 currently exercises director
   work only while the guest samples. Also run the same bounded planner
   workload alongside each slice of row 28's untimed fresh server
   reference fit. Count guest-wait jobs and actual overlapping server
   updates separately. Record calls and costs separately for the fit
   and companion. Keep each budget independent and row 22 free of
   companion work. This measures a synthetic planner load only.

## Check the cache and Copy

With fixed geometry and nonnegative burial, the static bottom is
`min(high + offset, low − burial)`. Its maximum is already reached at
zero. A small grid that fails there cannot clear on a raise. A lower
offset can fail earlier. Dynamic pieces skip those checks.

There is a separate risk on Copy. `Work.Tick` refreshes `Target` and
then evaluates the retained fit using the refreshed box. Even a small
allowed change to minimum Y can change the obstruction test. Preserve
the original definition and geometry with the B/C baseline, including
fallback B. Evaluate it at the requested offset against that original
snapshot. Use the new snapshot for the fresh authoritative result.
Compare them under the existing rules. Never trust a partial trace
that ends without a valid stopping reason. Reject an inconsistent
cache explicitly and withhold the write. Keep fresh Copy mandatory.

## Verification and player order

- Exercise deterministic jitter of ±0.02 and ±0.2 ms, a true 1/60 s
  saving at logged precision, an extra tick, a half-tick median, both
  sides of the 2 ms limits, equality (33.0001 minus 31.0001 ms) and a
  slow tail with equal ticks. Cover all
  four candidates, a failed baseline, a missed fixture quorum, idle-only
  and loaded-only wins, bad pairing and partial logs. Replay the old
  synthetic run for parser coverage only.
- Test both sides of pose limits, exact witness bits including a one-bit
  change, missing provider, injected spheres, access loss, cancellation,
  expiry, missing members and support. Include a rover that loses a
  hit after quick succeeds and a timing log missing one survey.
  Require the precise reason, no stale write and no leaked watches.
  Check a static cache stopping
  before the last grid at zero, a raise, an earlier failure on lowering,
  a corrupt prefix and a Copy refresh within tolerance that changes the
  minimum Y across the obstruction threshold. Compare with fresh fits.
- Build the isolated package, run focused and full checks, both schemas,
  deliberate regressions and both registered Torch sessions. Require
  actual overlap in row 28, matching terrain results and unchanged
  packet bounds. Archive hashes, reports, both run IDs and log excerpts.
  Obtain independent result review and separate approval for the exact
  new manifest and Unlisted probe item `3855806580` before uploading.
- Check both downloads. Rerun `/sg map` on EarthLike and Moon with the
  three expected fallbacks. Prepare the four stationary replicated
  fixtures. Run `/sg quick` before `/sg timing`. Require all 256 quick
  actions to pass without fallback and verify the actual fixture and
  support types. Exercise loss, cancellation and reconnect separately.
  Allow at least 30 minutes for the full run. There is no resume.
  Investigate drift before repeating an interrupted run. Restore the
  server after disconnect and save completion. Report any remaining
  limitations before recommending a production design.
