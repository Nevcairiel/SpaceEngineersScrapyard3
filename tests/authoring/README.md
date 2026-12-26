# Authoring probe ground trials

Use disposable worlds with autosave and trash removal off. The fixture
creates grids. It is compiled by the authoring probe project for the
whitelist check but is outside the mod that gets packaged.

## Prepare a copy

Copy [ScrapyardAuthoringProbe](../probes/ScrapyardAuthoringProbe) to
a separate local mod folder. Add [GroundTrial.cs](GroundTrial.cs) to
that copy's `Data/Scripts/ScrapyardAuthoringProbe` folder, alongside
`Probe.cs`. Load [ScrapyardExample](../../mods/ScrapyardExample) as
well, or copy its `NPC-SY_Rail_Bridge_1A.sbc` into the test mod's
`Data/Prefabs`. The cart uses the six suspension blocks and their
wheel grids from that prefab. Do not load both copies of the prefab.

## Offline Torch

Use an offline copy of [SYTest](../worlds/SYTest) and the existing
test host plugin on the dev server. Set both session names to the same
name starting with `SY11ProbeGround`. Replace the test mod list in
both checkpoint files with the probe copy and its prefab source.
Leave the normal suite world and case lists alone.

At ticks 120 and 300 after creating the fixtures, the trial reads
eight targets and casts a ray at a wheel on each cart. Selecting the
static deck itself must choose ground placement without sampling.
The separate cart on top must still report fixed placement. Require
`SY11Probe trial done`, no `SY11Probe trial exception` and no mod
errors. The log gives contact counts and signed gaps in millimetres.
Check the sample distribution as well as the verdict. The terrain
and mixed placements depend on the stock EarthLike height map.

The checked-in fixture covers the eight targets above. Separate Task 1
fixtures under `SY-Phase11-Work\Task1` tested a wheel on a static
chassis (`GroupCheck`), the saved station (`StationCheck`) and the
distant server ray (`Final-J`). What the ray showed is under
[Selecting live builds](../../docs/notes/authoring.md#selecting-live-builds).
Tasks 8 and 9 should cover these cases in the production tests.

## Local visual check

Use a creative offline copy of Earth Planet named `SY11 Ground Local`.
Aim at fairly level terrain 15–30 m away, clear of grids and people.
Use `/sy11deck` for a cart on a thin platform or `/sy11cart` for a
cart on bare terrain. Wait for it to settle. The fixture allows four
placements per session.

In Measure or Ground, click a wheel and then the chassis. Both should
give the same seven-grid box and report six wheels. The cart on the
platform should give `fixed` and the bare cart `ground`. Select the
platform itself for `ground` with a static-grid explanation and no
contact marks. Green marks indicate terrain,
orange marks grid contact and red marks a gap or inconclusive sample.
The contacts are a snapshot. Click again after moving the vehicle.
The red, green and blue axes above the selection show right, up and
forward. Loot outlines the selected block. Processing also outlines
up to 12 distinct neighbouring blocks in orange, using the 27 cells
around the hit. This tests drawing only. It applies no content rules.

The test item and controls are probes. They do not write placements
or process blocks. Leave this world without saving.

## Dedicated checks

Use the probe alone in a disposable Survival copy of the Earth
Planet world with the two settled carts. Keep the fixture and
prefab out of the upload. Check the inventory after `/sy11 tool`
with creative tools disabled. On foot at the station, `/sy11 far`
requests a fixed test ray at the distant Stereolith. Compare the
server hit with the client's local grid lookup. Use `/sy11 scan`
for a real camera ray in a cockpit and through a camera block.

While equipped, hold each control, use chat and the terminal, then
return to gameplay. Check for repeated actions and input leaking
through menus. Check the equip hint and switching with Reload
reassigned and unassigned. Restore the original binding afterward.
