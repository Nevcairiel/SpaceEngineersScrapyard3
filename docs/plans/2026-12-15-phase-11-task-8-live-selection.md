# Phase 11 Task 8 — Select live pieces and retain the parent

**Local host amendment, 2026-12-15.** Hendrik wants the same direct
measurement path for the host of an offline or online world.
Astra reviewed the plan and passed the local host amendment.

Start on local `master` at `6eb0279`.
Follow the [phase contract](2026-12-14-phase-11-authoring-and-settings.md#task-8--select-live-pieces-and-retain-the-parent)
and [working agreement](2026-12-15-phase-11-handoff.md#working-agreement).
The [Task 7 baseline](../Scrapyard-Implementation-Notes.md#phase-11-task-7-relative-placement)
has 3,514 unit tests and 43 Torch cases (37 + 6).

## The author’s workflow

Start with nearby, settled pieces in a world you host. Select a hangar
once. Measure its truck, then a dumpster beside it.
The truck on the floor gives a fixed pin. The dumpster on terrain
gives a ground pin. If the truck is on a different platform, that
platform can determine support. The hangar remains the parent. Select
a wheel or the chassis to measure the same vehicle. If any part of
the **child** is static, even when the hit is on a moving subgrid,
choose ground and explain why without casting support rays.

Task 8 implements the world operations for selecting, measuring and
clearing. Tests supply camera rays. Task 9 connects chat, camera
transport and private clipboard delivery. Task 10 draws results and
Task 11 owns batches. Leave commands, wire formats, client behaviour,
save formats, Workshop items, shipped XML, test probes and handheld
assets unchanged. No grant, spawn, property writes or persistent
selection in production.

**One measurement path.** When the local player hosts the world, pass
the active camera ray directly to the measurement service on the
simulation thread. This works offline and while hosting other players.
The host needs no network round trip, confirmed peer or signal
registration. Joining guests use the remote path independently.
Keep a finite ray limit. Distant targets are outside acceptance.

In multiplayer the remote client can do the same arithmetic given the
same inputs. Client and server accuracy have not been compared. The
[session](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Game/ScrapyardSession.cs)
loads `Content` and `Tracking` only on the world host. Even a nearby
hangar needs its tracked prefab reference and authored pivot. Send
the ray to that host in Task 9 and invoke the same service there.
A moving target may shift before receipt. Keep the motion warning.
Reuse the local client formatter and clipboard checks in both cases.

## 1. Local and remote callers, selection lifetime

Keep decisions, immutable identities, bounded sampling and the result
in `Engine/Authoring` under the [core scripts](../../mods/ScrapyardCore/Data/Scripts/Scrapyard).
Keep entities, events, grid reads, physics, the player roster and
terrain access in `Game/Authoring`. Follow C# 6, the Engine namespace
limits and the game whitelist. Use narrow adapters which tests can
supply. All game reads and selection mutations run on the simulation
thread. Make the following names internal implementation choices.

1. Accept `From(ray, optionalStructure)`, `Measure(ray, mode, optionalStructure)`
   and `Clear` with a verified caller and session or connection identity.
   Accept one of automatic, fixed or ground. Reject invalid or combined
   modes and inappropriate arguments before doing work. Task 9 parses
   the actual text and rejects conflicting tokens. Clear needs no ray.
2. Resolve a verified caller through one of two entry points.
   - **Local host.** For a local gameplay action require `Session.IsServer`
     and a non-dedicated game. Read `Session.LocalHumanPlayer` directly.
     Require a human with a nonzero ID and `IsUserAdmin`. Never accept a
     supplied caller ID or a packet selecting this entry point. Bind
     selection to an opaque local session token and that player instance.
     Reject an unavailable player or world. Retain the selection across
     visibility changes and guest joins or departures while the session,
     player, host role and access stay valid. Clear it on loss of any
     of those conditions. No online-mode or peer check on this path.
   - **Remote guest.** On a player-hosted or dedicated server follow
     `ScrapyardSession.Reports` for authenticated remote requests. Check
     `IsUserAdmin` and the current confirmed `SignalServer.ReportsFor(sender)`.
     Match the connection GUID and retain the peer instance as a lifetime
     check. Match the authenticated sender to one live non-bot guest.
     Refuse network requests in offline worlds and packets claiming
     the host’s identity. A guest cannot use or clear the host’s parent.
   - **Both.** The game’s `GetPlayers` returns the roster instances.
     Compare player instances by reference on use and sweep. Drop
     the selection on replacement even if GUID and peer are unchanged.
     A character or camera change alone leaves that player intact.
     Never trust a player, grid, self exemption or permission sent
     with the ray. Recheck before installing a parent and returning a
     measurement. A stale caller cannot use or clear a newer selection.
     Keep report sequences, notices and signal visibility independent.
3. Own one parent per local session or remote connection. Keep a selection
   generation, picked grid, sorted member IDs, reference, source,
   structure key or requested override and tracked identity where
   applicable. Keep actual grid instances only in the game watch.
   Install a replacement atomically after full resolution and watch
   setup. A missed or invalid replacement leaves a valid parent alone.
   Clear is idempotent. Return the generation and expose invalidation
   for future drawing and batch cleanup. Never keep a child after use.
4. Subscribe only for selected parents. Watch each member for
   `OnMarkForClose`, `OnGridSplit` and `OnGridMerge` including the survivor.
   Watch the mechanical group for membership changes and `OnReleased`.
   The game pools `IMyGridGroupData`. Detach handlers and release that
   reference during release. Mark stale before any deferred cleanup.
   Ignore late callbacks for replaced generations. Clean up after
   partial subscriptions, replacement, invalidation and session unload.
   Test two admins watching the same grid independently.
5. Check access on every operation. While selections exist, sweep
   only their owners at a bounded interval (propose 60 ticks) for
   missing players, lost access or loss of the local host role.
   For remote guests also check peer replacement and expiry. Clear
   on observed loss. Same-key renewals and signal switches preserve
   selections. A new guest peer invalidates only its predecessor.
   No scans of entities, physics or terrain in the sweep. Initialize
   and unload the service under the session's existing guards. An
   unavailable tracker or failed table load must not silently classify
   tracked grids as hand-built.
6. On every measurement, re-fetch each parent entity by ID and compare
   its instance, complete membership, source and mapping. Read the
   current pose and child in the same request. Rebuild live frames after
   edits. Discard a stale parent and explain how to select again.
   Reject any overlap between the two groups. A miss, invalid child,
   missing support, refused override or export failure leaves the valid
   parent unchanged. Neither success nor failure retains XML for reuse.

Return a typed success or a specific failure. Success identifies each
piece, grid count, selected grid and block, reference, frame source,
mode and reason. Include relevant warnings and Task 7’s `MeasuredPin`
for a measurement. A failure carries no placement or XML. Include
the current-pivot note, helper-block caveat and significant linear or
angular motion where applicable. Use finite velocities from all moving
parts and document the threshold used for a warning. A measurement is
a snapshot. Keep names and diagnostics bounded and safe through the
existing report text helpers. Do not log clipboard text.

## 2. Resolve a camera hit and its mechanical group

- Start with the probe’s **150 m** reach measured from the supplied
  camera. Require finite components. Follow the probe’s bounds of
  origin length squared below 1e16 and direction length squared
  within 0.0001 of one. Normalize, check a finite endpoint within
  the same bounds and reject an out-of-world origin before physics.
  Measure reach from the active view. A remote player’s actual
  camera cannot be verified from a supplied ray alone.
- Use the synchronous list overload of `MyAPIGateway.Physics.CastRay`.
  Compare valid fractions and positions on the segment. Never rely on
  list order. Ignore only the verified caller’s character and its own
  child entities. A seated character must not exempt a cockpit grid.
  Keep a first hit on the viewer’s grid, including a ray beginning
  inside it. Test and record what the game actually returns. Never skip
  a nearer voxel, other player, floating object or invalid grid to
  reach something behind it. Treat unresolvable hits, malformed hits
  or conflicting equal-distance hits as obstructed or ambiguous.
- Resolve a block entity to its own grid and slim block when available.
  Otherwise cross-check the physics hit with `WorldToGridInteger` just
  inside the surface, `GetCubeBlock` and an exact intersection on that
  grid. In the installed `MyCubeGrid.GetLineIntersectionExactAll` the
  nullable return holds a **cell**, and the out distance is in metres.
  It performs another cast on layer 24. Check grid, distance and
  cell consistency, allowing measured numerical noise. The “exact”
  path can nudge a physics hit into a cell and call `FixTargetCube`.
  Agreement with the first cell lookup alone cannot prove ownership.
  Accept a proven sole block on a single-block grid. When multiple
  blocks could own a hit, including a protruding wheel reaching into
  an occupied neighbour, require direct block identity or independent
  geometric evidence excluding the other candidates. If a candidate
  cannot be ruled out with the available API, report ambiguity. Never
  choose the closest cell by default. Keep grid ID, block minimum cell
  and definition for positive-hit diagnostics.
- Expand using `GetGridGroup(GridLinkTypeEnum.Mechanical)` and
  `GetGrids`. Include the hit grid exactly once. Require distinct live
  instances, IDs, nonempty grids, scene membership, usable physics and
  valid rigid transforms. Reject closing or preview grids and unreadable
  membership. Test singleton groups. A connector or landing gear lock
  alone never joins pieces. Treat additions and removals during reads
  as a changed selection.

**Work limits.** Start with 64 grids and 8,192 slim blocks per piece
as in the [probe](../../tests/probes/ScrapyardAuthoringProbe/Data/Scripts/ScrapyardAuthoringProbe/Support.cs).
Bound aggregate grid cell volume before enumeration using checked
extent arithmetic and a measured ceiling for sparse grids. Propose
one million cells per piece as the first test limit. `GetBlocks`
continues visiting blocks after its predicate returns false. Use
a bounded collector with an overflow flag, then refuse partial data.
Reject casts over 256 hits and cap selections at one per connected
admin. Charge retries against the same request. Measure elapsed time
and allocations on the largest supported examples and oversize inputs.
Game calls can traverse more objects internally than the mod retains.
Revisit limits if this causes long simulation ticks. Keep idle cost to
a clock comparison or less. Task 9 adds transport limits and throttling.

## 3. Resolve a piece frame

Use one resolver for both roles. Read `Tracking.Table.Find` for every
member before choosing a path. Keep relative transforms in double
precision. Feed Task 7 a `PiecePose` with the correct index and actual
reference world matrix. Share its rigid checks before any normalization
or fallback to identity. A failed recovery never installs a parent.

### Tracked

- If any member is tracked, require one live cluster, one piece index
  and one structure key throughout. Reject a mixed group, a piece still
  being placed, a detached index (−1), repeated or out-of-range indices,
  missing definition or measure, a size mismatch or a grid expected to
  have been removed. Cross-check all rows of that piece against the
  mechanical group and the surviving measured indices. Require a
  one-to-one match, including the reference. Name the missing or
  conflicting member and structure. Refuse incomplete or ambiguous
  mappings. Never downgrade a retained tracked choice to a live frame
  when tracking ends. A fresh pick with no tracked members can use
  the live path.
- Derive the original reference in prefab order. Skip grids with
  `Blocks == 0`. Compare `BlocksInFile − Removed.Count` and keep the
  first strict maximum. Unknown blocks left in the builder count.
  Verify this rule against `BuiltPiece.PrefabIndex[Reference]` and
  `ReferenceToPiece` from `PieceBuilder.Build` in tests. No cloning or
  loading prefab builders on the selection path. Use the actual
  `GridMeasure.ToPiece` of that reference. A moved rotor, piston or
  wheel still selects the same piece. Its current position matters for
  support. Do not average its pose with the reference.
- Keep the measured definition’s orientation, footprint and shifted
  pivot. A tracked piece already has a frame. Accept `as` naming the
  same structure as confirmation. For a different key explain which
  tracked definition owns the frame and refuse the conflict. Do not
  let `as` bypass mapping checks. The table stores no historical
  definition fingerprint. State this limitation when content changes
  between saves. Detect observable stale mappings without claiming
  that an unchanged key proves the same geometry.

### Live or pasted

- Sort grids by entity ID and blocks by minimum cell (X, Y, Z), then
  definition and orientation. Reject unresolved duplicate cells. Use
  a nearby common origin for `GridData.Saved` to keep box calculation
  precise. Keep each grid's real rotation and restore world position
  via its reference. Use `OrientationPick.MainGrid` and the existing
  orientation precedence. Equal candidates follow the stable order.
  Surface warnings about conflicting controls. Test identical results
  when the game enumerates in reverse or the user hits another member.
- Construct a temporary `PrefabData` from actual slim blocks. Use
  definition size before rotation, minimum cell, orientation, current
  functionality, type, subtype and the cockpit, remote and flight roles
  used by `GameData.Block`. Check `GridBoxes.CellsAsTurned` against the
  occupied extent. Preserve the main control flags and ship-control
  capability. The remote’s main flag is available on its builder.
  If needed read a copy for those controls only. Never copy whole live
  grids, inventories or custom data for measurement. Ignore ownership,
  loot and spawn processing. Fail visibly on unsupported geometry.
- Share the box, orientation and pivot stages of `PieceMeasurer`.
  Keep a separate live entry point so `SetStatics` and `ForceStatic`
  spawn checks stay in the prefab loader. In particular, the Task 1
  static small-grid deck is selectable even though a small prefab
  marked static fails loader validation. Preserve actual static flags
  for main-grid ranking and for placement. Keep the existing loader’s
  warnings, static restrictions and recorded boxes unchanged.
- Resolve `as <structure>` through `ContentLookup.Key` on the loaded
  structures. Handle qualified, unique, ambiguous and missing keys.
  Apply only supplied orientation, footprint and pivot overrides to
  this live snapshot. Carry any required static placement separately.
  Keep a parent override only for its selection, reapplying it on each
  fresh read. A child override ends with that request. Never remove,
  clear or force blocks static. Identify the source as live or live
  with the named overrides. Explain that helper blocks still count
  and can shift the box. Preserve any resolved key for later batch use.

## 4. Choose the placement

Check the whole child before probing. Combine live static flags with
the resolved definition’s measured and required static state. Use
`MeasuredPin.Fixed` or `MeasuredPin.Ground` only after the choice.

| Child and request | Action |
| --- | --- |
| Any static requirement, explicit fixed | Refuse and explain that static pieces require ground placement. No support casts. |
| Any static requirement, automatic or ground | Ground with the static reason. No support casts. |
| Fully dynamic, explicit fixed | Fixed, including in space. No gravity or support test. |
| Fully dynamic, explicit ground | Ground after map checks. No support casts. |
| Fully dynamic, automatic | Require usable natural gravity and current support evidence. Reliable grid only gives fixed. Reliable terrain only gives ground. |
| Ambiguous evidence | Preserve the parent. Explain the issue and offer explicit modes where valid. No placement. |

**Gravity and map.** Read natural gravity at the child's current
pivot for automatic support, including a zero/invalid check. Artificial
gravity alone cannot establish terrain placement. For either path to
ground require both pivots to have valid natural gravity on the same
live planet. Reuse the kept planets in `GameDirectorWorld` through a
read-only query. Check provider range and agreement with radial up at
both pivots. Refuse missing or overlapping providers, closing bodies,
a conflicting voxel body, unusable surface or divergent gravity.
`PlanetAt` chooses a winner on overlap and `GetClosestPlanet` checks
a spatial overlap. Neither alone proves a shared map. If the planet
service is unavailable, fail ground requests specifically. Dynamic
explicit fixed remains usable with valid frames.

Take `PlanetTerrain.SurfaceAt(parentPivot)`, its `UpAt` and the planet
centre to `GroundMap.Current`. Reject the planet centre sentinel and
non-finite or degenerate values before normalization. Preserve the
returned note about current pivots and fresh terrain height and tilt.
Use the planner’s height map for the map origin and actual physics for
contact. Digging and added voxels can change contact without changing
the height map. Never infer the original standing lift or ancestry from
the cluster seed. Use fixed mode without an invented standing ancestor.
Keep Task 7’s precision and vertical-heading refusals.

## 5. Calibrate support before choosing constants

**First implementation experiment after approval.** Reuse the
[ground trial](../../tests/authoring/GroundTrial.cs) in a disposable
test-only copy on `SY-Torch-DevServer`. Keep the packaged probes and
regular suite fixtures separate. Follow the [fixture procedure](../../tests/authoring/README.md)
and save run-specific output under `..\SY-Phase11-Work\Task8`.
Record and restore server settings and clean up spawned fixtures.
No player server, personal save or publication is needed.

1. Reproduce the original 5 × 5 small-block plate at the EarthLike
   first site near (61095.23828125, 0.5, 0.5). Verify the 0.148 m
   rise over 4 m. Compare the original and new sampling on the same
   settled poses at 120 and 300 ticks. Repeat at nearby offsets along
   both tangent axes, including across the positive-X axis and away
   from the seam. Use separate runs or clear the previous plate.
   Keep the air, slab, slope, both carts, static deck and half floor.
2. The [Task 1 results](../Scrapyard-Implementation-Notes.md#phase-11-task-1-probe)
   show seven terrain gaps of 50–53 mm and nine clear rays on that
   plate in both readings. Log the sample cell, start and end, local
   gravity, every hit type, distance, normal, ignored member and
   signed gap. Compare longer and slightly offset casts, starts above
   the surface, and a reverse check against the same column. Distinguish
   a missing underside from a missing external hit. Test for interior
   starts, edge effects and voxel misses. Use the height map only as
   a diagnostic. Prove a cause before labelling any miss as clear.
3. Exercise signed gaps of ±99, ±100 and ±101 mm with synthetic
   readings. Use controlled physical cases on both sides of 0.10 m
   and record the actual gaps after movement. Include the observed
   85 mm terrain and −102 to −114 mm deck readings, high unrelated
   hits, a mixed floor with missing terrain, a narrow beam, and a
   multi-block subgrid with a protruding collision shape. Test both
   an empty neighbouring cell and an occupied one. Include a regression
   where both cell lookups agree on the wrong neighbour. Require the
   actual block or a clear ambiguity refusal in both cases.
4. Compare coverage, false automatic choices and cost before selecting
   contact tolerance, numerical tie band, minimum independent columns
   and any retry. The probe’s 0.10 m and two contacts are comparison
   values. Keep final constants together with their evidence and
   boundary tests. If the nine misses remain unexplained, ambiguous
   columns that could hide mixed support must prevent automatic choice,
   even when the remaining contacts all agree. Report uncertainty
   instead of widening tolerance until a fixture passes.

### Sampling to evaluate

- Use live block bounds projected along local gravity. Start with the
  probe's wheel priority and lowest candidates in a 4 × 4 horizontal
  partition. Try up to eight wheel centres and sixteen other columns.
  Resolve ties deterministically. Deduplicate overlapping horizontal
  positions, count distinct contacts once and reject overflow or
  unresolved coverage. Never truncate a set of wheels and vote on
  those that remain. Include moving subgrids in both the geometry and
  the set ignored for support.
- Find the underside with a short upward cast from below. Accept the
  first child-group surface from below. Cast down across its contact
  window, ignoring every member of that group. Compute the signed
  gap as the dot product of hit minus underside with unit down.
  Discard out-of-window hits **before** choosing the first eligible
  external surface from above. A high unrelated hit cannot mask a
  floor. If a cast hides later hits, test a bounded recast starting
  just above the contact window. A floor ahead of terrain wins.
  Conflicting surfaces tied within measurement resolution are uncertain.
- Distinguish a measured gap beyond contact from an unresolved ray.
  Missing underside, unexplained misses, malformed data, unknown
  obstruction, mixed kinds, too few independent contacts or exhausted
  work budget give no automatic result. Airborne pieces remain
  uncertain. A wheel cart’s elevated chassis columns with measured
  gaps can coexist with reliable wheel contacts. Sample on each
  automatic request. Do no support work while idle or drawing.
- Budget at most 24 columns, two primary casts and one optional
  confirmation per column in production. Report counts and bounded
  reasons. Treat sparse sampling as evidence at observed points.
  Retain explicit overrides for unusual support arrangements.

## 6. Verification and delivery

**Unit tests.** Use supplied worlds, rosters, peers, entity generations,
cast lists and actual Task 7 output. Exercise the following separately.

- Valid, reordered and malformed hits, self character versus own grid,
  obscured target, conflicting ties, missing entity, exact reach,
  overflow, near-zero direction, nearby offset camera and inside-grid rays.
  Verify unauthorized requests perform no world work.
- Exercise both offline and online hosts without signal registration
  or a peer. Select, measure twice, clear, unload and enter a new world
  as the same user. Test missing local player, loss of host role and a
  guest packet claiming the host ID. A visibility change alone leaves
  the selection intact. On the same online host, add a remote admin
  with a different parent. Disconnect that guest and measure again as
  the host. Require independent state and no measurement packets
  for the host’s own requests.
  Compare identical settled inputs on local and remote paths. Keep
  actual camera and clipboard acceptance in Task 9.
- Shuffled members and blocks, duplicate IDs, mechanical versus
  connector and gear links, static deck and moving station wheel,
  reversed source and reference, unknown and removed blocks, equal
  builder counts, shifted pivot, moved subgrids, incomplete or mixed
  records, detached grid and ended cluster. Compare live measurement
  with independently built `PrefabData`. Exercise a qualified override
  and ambiguous lookup. Verify unchanged definitions and grid data.
- Independent admins, failed replacement, self-measurement through
  another subgrid, moving and edited parents, success twice, clear
  twice, close, merge survivor, split, mechanical detach and reattach,
  peer renewal, replacement, expiry, same-ID reconnect between sweeps
  with the same key and peer but a new player instance, lost permission,
  stale events, partial startup and unload. Count hooks and prove zero
  leftover subscriptions and zero idle probes.
- Every mode and refusal, absent gravity, different planets, invalid
  terrain, static override precedence and support-ray counts. Replay
  the signed gaps and missing readings from calibration. Reverse input
  order. Verify a floor masks terrain behind it, high hits do not mask
  support and a different supporting grid never replaces the parent.
  Check the resulting XML through the loader and planner. Preserve
  Task 7’s current-pivot qualification and no-output failures.

**Torch.** Register bounded first-session cases in `GameTestList` and
[InGameCases.txt](../../tools/InGameCases.txt). Use a test caller and
known nearby rays through the common world service. Inject the caller
at its validation boundary in this headless fixture. Do not impersonate
a local host in production. Keep entity reads, grouping
and casts real. Reuse the existing test helpers for
spawning, tracking and cleanup. Avoid relying on an empty cluster table.

1. Select the tracked Hangar #01 with its shifted pivot. Measure two
   different children against it. Cross-check reference and axes against
   the real builder. Turn a subgrid on a real mechanical prefab. Remove
   an expected grid and require refusal. Move a separate valid parent
   and measure again without reselecting it. Require the same generation
   and a new relative pose. Require reselection after structural
   invalidation. Include split, merge, close, independent admins and cleanup.
2. Build an untracked asymmetric piece and a rotated multi-grid copy.
   Check the live result with and without a named frame. Include
   helper blocks, an ambiguous multi-block collision, a miss, an
   obstruction and a ray from inside a grid. Use a nearby camera
   offset from the character, independent of any server view.
3. Build one static station with a thin driving deck and a moving
   mechanical subgrid. Park a separate dynamic cart on that same
   station’s deck. With an independent parent, hit the station through
   the moving subgrid and through the deck. Both must give ground,
   refuse explicit fixed and take zero support samples. Hit the cart
   through a wheel and its chassis. Require the same separate group
   and automatic fixed placement on both hits. Also retain the original
   wheel-on-static-chassis and thin-deck cases as calibration controls.
   Verify separation with a locked connector or gear and test both
   link types in the pure policy tests. Repeat the terrain, slope,
   airborne and half-floor cases with the calibrated policy. Record
   signed gaps, coverage, selected block, group, mode and reason.
   Require at least one reproducible dynamic terrain success. A known
   mixed fixture must never return a single automatic mode.
4. Isolate fixture locations, wait for stable physics, enforce tick
   limits and close only test-owned grids on success, failure and
   timeout. Verify no world or content changes survive the tests.
   Leave the existing saved-world and recorded plan checks intact.

**Acceptance.** Compare against `6eb0279`. In scratch copies inject a
wrong reference, connector membership, an ignored stale parent, a
static child reaching the probe, a masked contact and a missing
sample treated as a vote. Demonstrate a targeted failure for each.
Build with analyzers, check both generated schemas and run all unit
tests and both starts of `tools/Run-Tests.ps1 -TimeoutSeconds 590`
on `SY-Torch-DevServer`. Freeze the checkout, keep before and after
hashes, output, both run IDs, NEXT and DONE counts, matching Keen
excerpts and the result file. Inspect both logs, including errors the
runner does not check. Restore the disposable server and confirm it
has stopped. Record observed limits and unresolved cases in the design,
notes, roadmap and handoff. No stock client check until Task 9.

Get a fresh independent review of the plan before approval and commit.
Implement only after that commit. Get a fresh independent result review
and approval before separate code and documentation commits.
