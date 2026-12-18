"""Run with python -B -m unittest test_analyze in this directory."""
import contextlib
import io
import random
import tempfile
import unittest
from collections import defaultdict
from decimal import Decimal
from pathlib import Path

import analyze as probe


def samples(rotations=31):
    for i in range(rotations * 32):
        row = 29 + i
        fixture = i // 4 % 4
        loaded = i // 16 % 2 == 1
        arm = "ABCD"[(i + i // 32) % 4]
        for step, offset in enumerate([0, .25, .5, .75, .5, .25, 0, 0]):
            local = arm in "CD" and 1 <= step <= 6
            ticks = 0 if local else 2 + 21 * loaded - int(arm == "D" and step == 0)
            yield {k: str(v) for k, v in dict(
                row=row, step=step, arm=arm, loaded=loaded, fallback=False, offset=fixture + offset,
                ticks=ticks, ms=f"{ticks * 1000 / 60:.4f}", queue=21 * loaded, samples=10,
                reductions=0, stop=0, rule=0, peakMs=0, frameMs=0, bytes=0 if local else 600,
                server=10 if arm == "A" or step in (0, 7) else 0, guest=10 if arm == "D" and step == 0 else 0).items()}


def logs(run, rotations):
    for item in samples(rotations):
        row, step = int(item["row"]), int(item["step"])
        if step == 7:
            yield f"SYGround sink run={run} row={row} write=True review=False"
        yield f"SYGround sample run={run} " + " ".join(f"{k}={v}" for k, v in item.items())
        if step in (0, 7):
            fixture = (row-29) // 4 % 4
            wheels = 6 if fixture >= 2 else 0
            yield (f"SYGround survey run={run} side=server row={row} step={step} arm={item['arm']} "
                   f"fixture={fixture} grid={fixture+1} planet=100 static={fixture < 2} "
                   f"wheels={wheels} marks={wheels} terrain={6 if fixture==2 else 0} "
                   f"deck={6 if fixture==3 else 0} support={(0,0,100,200)[fixture]}")
    yield f"SYGround guest end Probe complete run={run} errors=0 fallbacks=0"


class Scoring(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.base, _, _ = probe.measure(list(samples()))

    def setUp(self):
        self.groups = {k: v.copy() for k, v in self.base.items()}
        self.excluded = defaultdict(set)

    def winner(self):
        with contextlib.redirect_stdout(io.StringIO()):
            return probe.decide(self.groups, self.excluded)

    def test_jitter_and_true_tick(self):
        for jitter in (0, 0.02, 0.2):
            rng = random.Random(199)
            for key, group in self.base.items():
                self.groups[key] = [s._replace(ms=max(Decimal(0), s.ms + Decimal(f"{rng.uniform(-jitter,jitter):.4f}")))
                                    for s in group]
            self.assertEqual(self.winner(), "D")

    def tie_inspect(self, load, fixture):
        self.groups["D", load, fixture, 0] = self.groups["C", load, fixture, 0].copy()

    def test_quorum_per_load(self):
        for load in (0, 1):
            self.groups = {k: v.copy() for k, v in self.base.items()}
            self.tie_inspect(load, 0)
            self.assertEqual(self.winner(), "D")
            self.tie_inspect(load, 1)
            self.assertEqual(self.winner(), "C")

    def test_fallback_chain(self):
        self.excluded["C"].add("fallback")
        self.assertEqual(self.winner(), "D")
        self.excluded["D"].add("fallback")
        self.assertEqual(self.winner(), "B")
        self.excluded["B"].add("wrong queue")
        self.assertEqual(self.winner(), "A")
        self.excluded["A"].add("invalid baseline")
        self.assertRaises(ValueError, self.winner)

    def test_b_needs_query_savings(self):
        key = ("B", 0, 0, 0)
        self.groups[key][1] = self.groups[key][1]._replace(server=80)
        self.assertEqual(self.winner(), "A")

    def test_p95_and_median_bounds(self):
        key = ("B", 0, 0, 7)
        a = self.groups["A", 0, 0, 7]
        a[:] = [s._replace(ms=Decimal("31.0001")) for s in a]
        for arm in "CD":
            self.groups[arm, 0, 0, 7] = a.copy()
        for value, expected in (("33.0000", "D"), ("33.0001", "D"), ("33.0002", "A")):
            self.groups[key] = [s._replace(ms=Decimal(value)) for s in a]
            self.assertEqual(self.winner(), expected)
        for changes in (dict(ticks=3), dict(ms=Decimal("33.0002"))):
            self.groups[key] = a.copy()
            self.groups[key][-2:] = [s._replace(**changes) for s in a[-2:]]
            self.assertEqual(self.winner(), "A")

    def test_median_can_fail_with_identical_tails(self):
        key = ("B", 0, 0, 7)
        for name, changes in (("ticks", dict(ticks=3)), ("elapsed", dict(ms=Decimal(38)))):
            a = self.groups["A", 0, 0, 7]
            a[-2:] = [s._replace(ticks=4, ms=Decimal(50)) for s in a[-2:]]
            self.groups[key] = [s._replace(**changes) for s in a[:-2]] + a[-2:]
            self.assertEqual(self.winner(), "A", name)

    def test_both_measures_in_same_fixture(self):
        for delta, expected in (("14.6666", "C"), ("14.6667", "D")):
            for fixture in (0, 1):
                group = self.groups["C", 0, fixture, 0]
                self.groups["D", 0, fixture, 0] = [
                    s._replace(ms=s.ms - Decimal(delta), ticks=s.ticks-1) for s in group]
            self.assertEqual(self.winner(), expected)
        for fixture in (0, 1):
            group = self.groups["D", 0, fixture, 0]
            group[1:16] = [s._replace(ticks=2) for s in group[1:16]]
        self.assertEqual(self.winner(), "C")

    def test_c_and_d_must_both_beat_b_for_adjustments(self):
        for arm in "CD":
            for fixture in (1, 2):
                for step in range(1, 7):
                    self.groups[arm, 0, fixture, step] = self.groups["B", 0, fixture, step]
        self.assertEqual(self.winner(), "B")


class Evidence(unittest.TestCase):
    def test_invalid_records(self):
        rows = list(samples(1))
        for key, value in (("ticks", "-1"), ("ticks", "1.5"), ("step", "2"), ("ms", "NaN"),
                           ("ms", "-1"), ("ms", "Inf"), ("offset", "0.5"), ("bytes", "-1"),
                           ("arm", "C"), ("guest", "-1"), ("loaded", "True"), ("server", "-2"), ("server", "0")):
            broken = [dict(rows[0], **{key: value})] + rows[1:]
            self.assertRaises(ValueError, probe.measure, broken, 1)
        for bad in (rows[:-1], [rows[1], rows[0]] + rows[2:], [rows[0]] + rows[:-1]):
            self.assertRaises(ValueError, probe.measure, bad, 1)
        del rows[0]["ticks"]
        self.assertRaises(KeyError, probe.measure, rows, 1)

    def test_nonzero_b_calls_and_bad_queue(self):
        rows = list(samples(1))
        rows[9]["server"] = "1"
        rows[-1]["queue"] = "0"
        self.assertEqual(set(probe.measure(rows, 1)[1]), {"B", "D"})

    def test_correlate_quick_and_live(self):
        with tempfile.TemporaryDirectory() as tmp, contextlib.redirect_stdout(io.StringIO()):
            path = Path(tmp)/"run.log"
            quick = list(logs("short", 1))
            long = list(logs("full", 31))
            def analyze(lines):
                path.write_text("\n".join(quick+lines), encoding="utf-8")
                return probe.analyze(path, path, "full", "short")
            self.assertEqual(analyze(long), "D")
            self.assertIsNone(probe.analyze(path, path, "short"))
            self.assertRaises(ValueError, analyze, long[:-1])
            dropped = [line for line in long if "survey " not in line or "row=30 step=7 " not in line]
            self.assertRaisesRegex(ValueError, "survey", analyze, dropped)
            changed = [line.replace("support=200", "support=300") for line in long]
            self.assertRaisesRegex(ValueError, "changed since quick", analyze, changed)
            lost = [line.replace("deck=6", "deck=5") if "row=1020 step=7 " in line else line for line in long]
            self.assertRaisesRegex(ValueError, "wheel evidence", analyze, lost)
            mixed = [line.replace("deck=6", "deck=5").replace("terrain=0", "terrain=1")
                     if "deck=6" in line else line for line in long]
            self.assertRaisesRegex(ValueError, "Deck support", analyze, mixed)


if __name__ == "__main__":
    unittest.main()
