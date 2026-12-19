"""Synthetic traces only. A simulated joystick flag does not test hardware."""
import io
import json
from pathlib import Path
import re
import unittest

from analyze import BASE, SAMPLE, analyze, wheel_flags
from stage import SCRIPT


class TraceTests(unittest.TestCase):
    def setUp(self):
        self.lines = ["\t".join(BASE + SAMPLE)]
        self.counts = dict(input=0, tick=0, draw=0, previews=0)
        self.mode = "adjust"
        self.row("start")

    def row(self, event, **values):
        if event in ("tick", "draw", "input"):
            self.counts[event] += 1
        self.counts["previews"] += int(event == "add") - int(event == "remove")
        row = dict(seq=len(self.lines), ms=len(self.lines), event=event, mode=self.mode,
                   frame=self.counts["tick"], **self.counts, **values)
        keys = BASE + SAMPLE if event == "input" else BASE
        self.lines.append("\t".join(str(row.get(k, 0)) for k in keys))

    def report(self, finish=True):
        if finish:
            self.row("stop")
        out = []
        flags = analyze(io.StringIO("\n".join(self.lines)), out.append)
        return flags, "\n".join(out)

    def test_pause_callback_registration_and_stalled_simulation(self):
        cs = (Path(__file__).parent / SCRIPT).read_text(encoding="utf-8")
        order = re.search(r"\[MySessionComponentDescriptor\(([^)]+)\)\]", cs).group(1)
        self.assertIn("MyUpdateOrder.BeforeSimulation", order)
        self.assertIn("MyUpdateOrder.AfterSimulation", order)
        self.row("input")
        self.row("tick")
        self.row("pause")
        self.row("draw")
        self.row("input", cursor=1)
        self.row("draw")
        self.row("input", cursor=1, delta=-120, current=-120)
        self.row("tick")
        _, text = self.report()
        self.assertIn(" p0 pause", text)
        self.assertIn("tick callbacks between successive inputs {1: 1, 0: 1}", text)

    def test_header_matches_recorder(self):
        cs = (Path(__file__).parent / SCRIPT).read_text(encoding="utf-8")
        header = cs.split("_log.WriteLine(", 1)[1].split(");", 1)[0]
        self.assertEqual(self.lines[0], "".join(map(json.loads, re.findall(r'"[^"]+"', header))))

    def test_reversal_and_reset_indistinguishable_by_totals(self):
        for direction in (120, -120):
            self.assertEqual(["ambiguous-zero"], wheel_flags(direction, direction, 0, -direction))
            self.assertEqual([], wheel_flags(direction * 2, direction * 2, direction, -direction))
            self.assertEqual([], wheel_flags(0, 0, 0, 0))

    def test_disabled_repeat_and_scaled_position(self):
        self.row("input", current=120, delta=120)
        for x in (-1, -0.75, 512):
            self.row("input", previous=120, delta=-120, x=x)
        flags, text = self.report()
        self.assertEqual({"ambiguous-zero": 3, "discontinuity": 2}, flags)
        self.assertIn("xy=-0.75,0", text)

    def test_missed_sample_without_a_return_to_zero(self):
        self.row("input", current=120, delta=120)
        self.row("pause")
        self.row("input", previous=0, current=60, delta=60)
        self.assertEqual({"discontinuity": 1}, self.report()[0])

    def test_preview_gone_on_click(self):
        self.row("input", paste=1)
        for event in ("add", "closing", "remove"):
            self.row(event)
        self.row("input", left=2)
        flags, text = self.report()
        self.assertEqual(1, flags["preview-between-inputs"])
        self.assertIn("p0 since-input=add,closing,remove left=2", text)

    def test_preview_before_first_or_after_last_input_has_no_bracket(self):
        self.row("add")
        self.row("remove")
        self.row("input")
        self.row("add")
        self.row("remove")
        flags, text = self.report()
        self.assertNotIn("preview-between-inputs", flags)
        self.assertNotIn("preview-between-inputs", text)

    def test_two_complete_preview_intervals_between_samples(self):
        self.row("input")
        for _ in range(2):
            self.row("add")
            self.row("remove")
        self.row("input", right=2)
        self.assertEqual(2, self.report()[0]["preview-between-inputs"])

    def test_preview_spans_an_input_while_another_grid_comes_and_goes(self):
        self.row("add")
        self.row("input")
        self.row("add")
        self.row("remove")
        self.row("remove")
        self.row("input")
        self.assertNotIn("preview-between-inputs", self.report()[0])

    def test_visible_preview_and_dismissal(self):
        self.row("input")
        self.row("add")
        self.row("input", right=2)
        self.row("remove")
        self.row("input", escape=1)
        flags, text = self.report()
        self.assertFalse(flags)
        self.assertIn("p1 since-input=add right=2", text)
        self.assertIn("p0 since-input=remove right=0 escape=1", text)

    def test_multiple_samples_per_draw_and_simulated_gamepad(self):
        self.row("input", meter=1)
        self.row("input", meter=1, joystick=1, shift=1, current=30, delta=30)
        self.mode = "b"
        self.row("mode")
        self.row("tick")
        self.row("tick")
        self.row("draw")
        self.row("input", meter=1, previous=30, current=270, delta=240)
        flags, text = self.report()
        self.assertFalse(flags)
        for result in ("joystick=1", "('adjust', 30)", "('b', 240)",
                       "tick callbacks between successive inputs {0: 1, 2: 1}",
                       "draw callbacks between successive inputs {0: 1, 1: 1}"):
            self.assertIn(result, text)

    def test_reject_incomplete_or_corrupt_recording(self):
        self.row("input")
        with self.assertRaises(ValueError):
            self.report(finish=False)
        self.counts["draw"] += 1
        with self.assertRaises(ValueError):
            self.report()

    def test_reject_fault_and_wrong_width(self):
        self.row("input")
        self.row("fault")
        with self.assertRaises(ValueError):
            self.report(finish=False)
        self.lines.pop()
        self.lines[-1] += "\t0"
        with self.assertRaises(ValueError):
            self.report()
