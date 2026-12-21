# Phase 11, Task 13 — Ground preview multiplayer probe

Plan for approval, 18 December 2026. Start from master `7750af8`.
This authorizes a disposable diagnostic after approval. Keep the
[Ground contact plan](2026-12-18-phase-11-task-13-ground-contact.md)
in force for production. Decide on any amendment after the probe.
Follow the [working agreement](2026-12-15-phase-11-handoff.md#working-agreement).

## Decision to make

Where should Inspect sample terrain and where should Raise and Lower
apply an offset? Start with a **server-supplied fit and local adjustments**
as the candidate to beat. A server-retained fit can give the same terrain
savings with simpler delivery. Guest sampling must justify its additional
map, lifecycle and precision risks with faster usable inspections.

The [step 1 implementation](2026-12-21-phase-11-handoff-archive.md#ground-contact-calculation)
already shares the planner. The subsequent scratch study is under
`..\SY-Phase11-Work\Task13\Hybrid`. In one dedicated process, eight
evaluations of each of 32 cases took 10,784 surface queries with fresh
fits and 1,376 with reuse. This follows from repeating the same work
eight times with one map origin per case. It establishes no guest speedup.
The archived game case covered one region on EarthLike. It did not
demonstrate changes in verdict with offset. A separate 242-case synthetic
sweep confirmed both the static and dynamic transitions below.

## Scope and operation

- Build the probe under `tests/probes/ScrapyardGroundProbe`. Stage a
  disposable package outside the checkout with the exact core planner
  sources and test-only instrumentation. Keep the normal core package,
  existing commands, saves and example content unchanged. Reuse existing
  planner and wheel code. Keep a reproducible manifest of generated and
  copied files. Verify game calls and whitelist against the installed build.
- One authorized player starts a scripted sequence by private probe
  command. Provide progress, cancel and a final summary. Automate the
  fixed cases and comparisons. Ask Hendrik only for a join, manual grid
  actions where needed, a hitch report and a reconnect. Never write the
  real clipboard. Use a test sink recording only the approved value or
  a withheld write. Never edit terrain or the selected build.
- Use a separate versioned secure protocol. Check direction, sender,
  current admin access, session, request, sequence and revision at both
  ends where applicable. Limit work to one run and a bounded fixture list.
  Reject stale, duplicate, malformed and oversize inputs. Client timings
  and digests are diagnostics only. The server selects all sites, grids,
  rules and test cases. Never accept guest geometry as authority.
- First exercise the codec, scheduling and fixtures with unit tests and
  registered Torch cases on the isolated dev server. Freeze inputs,
  archive results and review the exact package before a guest run.
  Use the [Unlisted probe item](../../tools/WorkshopTestItems.json)
  only after separate approval of its exact target and manifest. Check
  downloaded hashes. Start a disposable loopback world on the player
  server with a stock client, EarthLike, a smaller body and the test
  grids. Never run both servers together. Restore configuration and
  verify shutdown. No release or Core Workshop update.

## Compare four experiments

Use the same server pick, validated geometry, rules, live survey and
pose snapshot in all arms. The guest receives the processed footprint,
static flag and effective settings by value. Omit the full content
registry. Repeat each adjustment at the same captured pose. Run fresh
reference calculations outside the timed interval. Keep the real
director budget independent.

| Arm | Inspect | Raise and Lower | Copy |
| --- | --- | --- | --- |
| A · Current baseline | Full server fit | Fresh server fit and reply | Fresh server check |
| B · Server keeps fit | Full server fit, bounded result | Server recomputes placement from retained fit and replies | Fresh server check |
| C · Server sends fit | Server returns reusable fit | Guest recomputes placement locally | Fresh server check |
| D · Guest samples | Server returns geometry and exact frame, guest samples | Guest recomputes placement locally | Fresh server check |

B and C retain the original server fit for comparison. In D charge
the server for map origin and pivot queries and any map checks. Send
the actual pivot ground and level basis (right, forward, up), map
origin, heading and step at full precision. Preserve the planner's
query order. Include the canonical site and facing so the guest can
independently derive the frame in a separate diagnostic pass. Do not
derive the approved inputs from the guest's interpolated grid.

For B–D fill the reusable fit at zero offset, then evaluate the exact
initial value. Keep the full fit, ordered small-grid highs, lowest
block heights, sample counts and peak positions through the first
failure. Validate finite values and nonnegative minimum burial.
Capture an explicit terminal status for an unreadable or oversized
rectangle. Never use a partial fit as a success. Recompute the world
pose, tilted footprint, reach, masking and first obstruction for each
offset. Share the planner decision code. Never reconstruct the fit
from the displayed dots. Wheel readings describe live support and stay
separate. Refresh them on a new verified snapshot, never on a local step.

## Correctness trials

1. **Map and frame.** Use server-defined coordinates and test shapes
   independent of grid visibility. On each body sample all six face
   centres, both sides of a face seam, a footprint crossing it and a
   steep site. Log the planet ID, radius, step and build. On the same
   machine require bit-identical surface coordinates for identical
   query inputs. Compare the ordered query and result streams with
   a digest and bounded mismatch replay. Compare cache construction
   against a fresh zero-offset calculation, including the full ordered
   trace through the first failing rectangle. Compare each evaluated
   trial against a fresh calculation at its actual offset. Require
   matching logical sample count and stopping grid, extrema indices,
   Low, High, slope, bottom, transform, obstruction, failure and rule
   flags. Count actual calls and reductions on each peer separately,
   including witnesses, setup and fallback. Record the largest difference
   with guest-derived axes separately. A same-PC pass leaves different
   CPUs and runtimes untested.
2. **Offsets that change decisions.** Run deterministic fixtures on both
   peers in game and compare each trial with a fresh server calculation.
   Label synthetic terrain separately from real planet queries. Use
   `Hybrid/AfterReview/projects/ScrapyardUnitTests/Planning/FlipTests.cs`
   in the scratch study as the reference for the first two fixtures.
   - A 6 × 2 × 6 m static box on level ground with small grids at 3,
     0.7 and 1.5 m should fail first on grid 1 at -5 m, then grid 2
     at -1 m, then pass at -0.75 m. Expect 19, 28 and 37 standing
     samples respectively even when the cache filled all 37. At -0.5 m
     and above the 0.5 m burial cap controls the bottom.
   - A 10 × 4 × 10 m dynamic box with pivot shifted 8 m in X over a
     30 m pivot bump on a 20° plane must fail reach at +8.50 m and pass
     at +8.75 m. Both take ten standing samples. Counts alone cannot
     prove the correct outcome.
   - On real terrain derive a test-only burial or small-grid threshold
     from a measured high, then straddle it with two offsets. Include a
     rule within 0.01° or 1 cm of rejection. Log per-case results and
     require a real change. An unexercised transition is a coverage gap.
3. **Map failures.** The installed game can replace all six height-map
   faces with zeroes after a face load failure. The resulting inner-radius
   sphere passes a finite-coordinate check. In a test adapter inject a
   missing provider, nominal-radius sphere and inner-radius sphere. Check
   server witness points with distinct heights before permitting a guest
   preview. If witnesses are unavailable or inconclusive, use B. Verify
   no invalid preview escaped. Matching a few witnesses cannot prove
   parity at every point.
4. **Lifecycle.** Recheck the guest's member list, pose and supporting
   grids during sampling, before display and while visible. Repeat
   these checks after hiding and restoring the preview. Time only
   verified nearby live targets. A missing grid is a lifecycle case.
   The server independently watches identity, access and pose and
   revokes stale revisions. Test
   parked jitter, movement, split, close, missing guest grid, switch,
   cancel, disconnect and reconnect during work and before Copy. Hide
   stale marks, retain only the same target's draft when appropriate,
   and require a fresh selection or refresh after loss. No stale writes,
   orphan watches, queued work or callbacks. Exercise destructive changes
   only on test-owned fixtures in the isolated game suite.

## Copy and trust

The two local arms have a guest draft counter distinct from the
server selection revision. The guest sends the exact absolute offset
for validation with its ticket and expected selection revision. It never
supplies a baseline fit for the server to trust. Recheck access, whole
group, mapping, settings, planet and pose. The server computes a fresh
full fit at the requested offset. In B and C it also evaluates that
offset against its retained baseline. Return a correlated authoritative
result. A lost identity invalidates the target.

The client compares the reply with the displayed draft and checks all
delivery guards before a simulated write. Require exact agreement on
discrete rules and failures. Record numeric tolerances before the live
motion check and test each side. Inject an incorrect guest verdict and
height. A mismatch must withhold the write, show the authoritative
replacement and bind it to a new revision. For an unchanged valid
replacement the next explicit Copy must succeed. A rejected replacement
must keep blocking the write. Also inject a local rejection where the
server accepts. Allow the server recheck, show the replacement without
writing and require explicit confirmation. A parked unchanged case
must succeed on the first press. Race a later adjustment and Clear
against a late reply.
Require zero writes from superseded requests. The clipboard sink must
never receive a value obtained solely from a guest calculation.

## Packet budget to test

These are proposed maximum byte reservations for the probe. Encode
actual worst cases and validate lengths before allocation. Include
the header inside the 4,096-byte cap. No multipart delivery. Bound
display text by encoded length, using opaque IDs for identity.

| Common fields | Reserved bytes |
| --- | ---: |
| Envelope and ticket | 53 |
| Revision, IDs, counts, status, flags and timing metadata | 128 |
| Two display labels of 192 UTF-8 bytes with length prefixes | 388 |
| 64 member IDs | 512 |
| Reference and piece poses | 144 |
| Effective box and four single-precision settings | 40 |
| Eight live wheel records with bindings at 160 bytes each | 1,280 |
| **Total common** | **2,545** |

| Reply | Additional fields | Total bytes |
| --- | --- | ---: |
| A/B or fresh Copy | 208 for placement plus 64 relative points at 12 bytes | 3,521 |
| C | Same plus 63 small-grid records at 28 bytes | 5,285 |
| D | 192 for site, facing, frame, step and heading plus 63 rectangles at 20 bytes | 3,997 |

D has 99 spare bytes. Budget two server-chosen witness pairs of
world query and result at 48 bytes each, using a fixed order. With
these pairs D reaches 4,093 bytes. Charge both peers for checking
them. Require distinct radial heights on the selected body within
a bounded search or use B. Validate the entire encoded message.

The 28-byte record reserves 8 for High, 4 for lowest Y, 4 for count
and 12 for the position relative to the anchor. Only display points
may lose precision. Include an obstruction and all mandatory status
in the fixed fields or revise the estimates. C exceeds the limit even
without optional dots in this stress case. Keep corners, eligible
pivot, extrema, wheel evidence and required warnings. Exercise
multibyte labels, 63 small grids, tracked definitions with extra
rectangles and deliberately overlong input. Fall back directly to B
when C or D cannot fit. Refuse an oversize mandatory B reply explicitly.

## Timing and decision

- Use nearby replicated silo, bridge, parked rover on bare terrain
  and parked rover on deck. Pin fixture IDs and starting poses per
  run. Use the same aimed ray for a fixture across arms. Inspect at
  the effective value, Raise three times and Lower three times by
  0.25 m, then simulate Copy. Wait for each result before proceeding.
  Use the same tested decimal stepping rules throughout. Keep negative
  tests and reference calculations outside these timed sequences.
- Measure from simulated input dispatch to the first guest update
  at which the checked result and markers are ready for display, or
  the final sink decision for Copy. Include encode, transit, queue,
  sampling, validation and any fallback on the guest elapsed clock.
  Count same-update completion as zero tick boundaries. Log server
  queue delay and work separately on its own clock. Avoid subtracting
  unsynchronised timestamps. Report cold start separately. Rotate arm
  order. Run at least 30 paired warm trials per ordinary fixture and
  load condition. Report median, p95, worst, bytes, Busy and timeout
  counts, with individual site and offset rows.
- Test idle and controlled contention. Put measured work behind the
  same seven synthetic jobs while leaving the eighth slot available.
  Use seven identical 529-point fits ahead of Inspect at the default
  500-call cap. Restore that backlog before each adjustment in every
  arm, including local steps. Log actual job sizes and completion ticks. Exercise a full
  eight-slot admission separately and expect Busy. Keep pick, survey,
  access and binding costs comparable. No privileged bypass in D.
- Honour the Task 13 budgets and 600-tick deadline. Yield between
  ticks. Time a near-limit 99,855-point primary fit separately, with
  and without a competing director job. Measure peak guest work per
  tick and frame intervals against a matched idle control. Record
  visible hitches and any unavailable timing API. Report failures
  separately from successful latencies.
- Require correctness, Copy safety and lifecycle checks for all four
  arms. If A fails, fix the baseline before drawing conclusions. Log
  fallback frequency and end-to-end latency. A fallback is neither a
  parity pass nor a speed win for the arm that triggered it. Separate
  deliberately injected faults from ordinary trials.
- Apply these safeguards to **every** comparison below, separately
  for Inspect, adjustments and Copy, for every ordinary fixture at
  idle and under load. Require no higher p95 latency, no additional
  Busy responses, timeouts or other failures, no ordinary fallback
  and no new visible hitch. Also check near-limit frame behaviour.
  Compare each candidate to A as well as to its named comparator.
  A faster adjustment cannot excuse a slower Copy or Inspect tail.
- First qualify B against A. Allow tied latency if B removes repeated
  work. Require zero new terrain samples on unchanged adjustments,
  fewer total server terrain calls over the full sequence including
  Copy, and a paired median latency no worse than A for each action
  and fixture in both conditions. Keep A if B fails. Both local
  designs depend on a qualified B for fallback.
- For C and D require a median saving of at least one nominal tick
  (16.7 ms) on paired elapsed times for at least three of the four
  ordinary fixtures, separately at idle and under load. Compare C
  against B for adjustments. D must beat B for adjustments and C for
  Inspect. If C does not qualify, compare D directly against B on
  both actions. D must also pass guest parity. Choose D only if both
  comparisons pass. Otherwise choose C if qualified, then B if
  qualified. Inconclusive evidence favours the simpler qualifying arm.
  Retain A if no alternative qualifies. Keep at most one local arm
  and B in production.

Archive raw logs, both run IDs, hashes, packet boundaries, results,
limits and independent review. Report untested hardware and scenarios.
Before production changes seek approval of a Task 13 amendment covering
the winning design, refresh after movement, step arithmetic, draft
ownership, server revisions, pending actions, wire format and Copy.
