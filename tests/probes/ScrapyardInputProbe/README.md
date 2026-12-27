# Stock-client input probe

This disposable offline probe records the callbacks visible to a local mod.
It has no Scrapyard runtime, tool actions, clipboard access, input blocking
or networking. Select, Adjust, B and Measure are trial labels only.
The tool's rules for the wheel are in `WheelInput` and `GroundInput`. If a
run contradicts one of them, change the unit tests of that rule first.
Never upload the probe to the Workshop.

## What a run must answer

- The direction and the units of the wheel, which resets are seen and
  which are missed, which signals of a paste can be used, what replaces
  a blocked gesture, and what a conflicting Reload binding does.
- Whether a real turn back to a total of exactly 0 can be told from a
  reset. It counts as real only if the probe tells the two apart every
  time: with equal steps up and down, in both orders, after focus
  returned, with focus lost and with input disabled. Otherwise the tool
  skips that step, says so and waits for a sample without movement.
- That Ctrl, Alt, Look Around, a gamepad used last (`IsJoystickLastUsed`)
  and a conflicting Reload stop the wheel. Clicks and the wheel do
  nothing in chat, menus and pause, with a hidden HUD, with another
  tool, as spectator and without focus.
- That a paste causes no Inspect, no Clear and no write to the clipboard.
  One of them fails the run. Without a reliable signal that the whitelist
  allows, the gesture stays off. Bring the trace and the alternatives to the
  maintainer.

## Prepare a fresh copy

From the repository root, use Python 3.9 or newer. Set `$world` to the
designated **SY11 Motion Local** test directory and `$stage` to an unused
directory outside the checkout and game folders.

```powershell
$probe = 'tests/probes/ScrapyardInputProbe'
dotnet build projects/ScrapyardInputProbe/ScrapyardInputProbe.csproj -p:Platform=x64
python -B -m unittest discover -s $probe
python -B "$probe/stage.py" $stage --world $world
```

Staging copies the probe script and seven unchanged meter assets. The optional
world copy checks both settings files for offline Creative, copy/paste,
autosave off and the expected local mod list. It keeps the existing local
SY11MotionExample definitions. Check that mod contains no scripts. Compare
the files with `files.sha256`. With the client closed, install SY11InputProbe
as a new local mod and SY11 Input Local beside the source test world.
Never overwrite an existing folder or publish these files.

## Record short trials

Load **SY11 Input Local** in the stock client. Equip the SY Authoring Tool
in slot 1. Enter commands in chat. Wait for neutral input after closing
chat. Use `/syi mark` between trials only, since chat itself changes focus.
Use `/syi stop` after each pass. A new recording gets a new file.
The recorder also stops on unload or at about 15 minutes or 300,000 rows.
Exit without saving.

1. Enter `/syi adjust`. Turn one detent up and one down with a pause
   between them. Alt-Tab away and back. Repeat down then up. Stop.
   Record the physical order, view and whether the meter stayed equipped.
2. Repeat each order after focus returns. Leave a nonzero total before
   losing focus in both directions. Return while still scrolling. Compare
   chat, menu, pause, hidden HUD, spectator, unequipped and another tool.
   Try a quick spin, partial turns if supported and changing Shift during
   a spin. Use `/syi b` for uninterrupted bursts to compare with the unit
   tests of `GroundInput` for a pending reply. This probe sends no server
   requests.
3. Test first and third person, zoom, Ctrl, Alt, Ctrl+Alt rotation speed,
   Look Around and Reload. Record original bindings before remapping.
   Try primary, secondary, modifier, mouse and conflicting assignments,
   then restore them. Mark gamepad-last as simulated if unavailable.
4. In both `/syi select` and `/syi adjust`, copy a disposable grid, try
   Ctrl+wheel, left and right clicks, successful and blocked paste, Escape
   and slot 0. Try opening and dismissing a preview quickly. Note whether
   it was visible, what closed it and what the next click did. Check for
   input callbacks between opening and closing before claiming coverage.
   Repeat with `/syi measure` for a passive baseline. Separately observe
   the existing Measure tool in the unmodified local test build. A label
   cannot show Inspect, Clear or a clipboard write. Any unintended action
   fails the run, in Measure, Ground and Loot alike. Repeat with a parent
   selected and verify that paste leaves the parent, From/Child mode and
   placement unchanged.

## Read the evidence

Look for `SYInput-*.tsv` under the game's local Storage folder. The client
log records the filename and stop reason. Use a completed file and retain
the raw trace with the physical trial notes outside the repository.

```powershell
python -B "$probe/analyze.py" $trace
```

Each row has sequence, elapsed milliseconds, event, trial, input, simulation,
draw, gameplay frame and tracked preview count. Only input rows sample
controls. Mouse buttons and the three bindings use 0 for up, 1 for held
and 2 for a new press. Each binding lists primary key, secondary key,
mouse and resolved action separated by slashes. Key fields include the
modifier number. No typed text, clipboard contents or player IDs are logged.
The probe counts ticks in UpdateBeforeSimulation. It also registers for
AfterSimulation because MySession.CheckUpdate sends UpdatingStopped to
that list. Look for a single `pause` row when simulation stops. Input and
draw callbacks may continue while the tick count stays fixed. Compare
with the client's Updating stopped and Updating continues log entries.
GUI flags, camera, tool, callback gaps
and mouse coordinates are observations. None proves window focus.

Compare raw signed deltas and callback intervals with GroundInputTests
and GroundInputRegressionTests. Verify 120 units per detent empirically.
MyVRageInput.ClearStates can save the old total and clear the current one.
GetMousePosition scales the internal coordinates and input may overwrite
them. Treat a discontinuity or nonzero return to zero as a reset before
clamping. Require neutral input to rearm. Retain the reset hint and
Shift-click fallback unless both reversal orders can be distinguished
reliably from resets. Do not infer a reset from mouse position alone.

In the installed build the GUI can process a successful paste and
MyClipboardComponent can deactivate before session input. Direct access
to its active state and MySandboxGame.IsPaused failed the MDK whitelist.
CubeBuilder.IsActivated describes block creation. Grid preview add,
closing and removal events can include projectors or arrive too late.
The reader counts a preview between inputs only when the tracked set goes
from empty to nonempty and back to empty between two recorded inputs.
Overlapping previews can hide a single grid's lifetime. A missing event
does not rule out paste. Keep affected gestures disabled
through paste, dismissal and neutral rearming until a reliable guard is
demonstrated. Bring unresolved cases to the maintainer before enabling them.
