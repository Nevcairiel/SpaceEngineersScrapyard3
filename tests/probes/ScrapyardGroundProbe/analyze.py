"""Score one live Ground probe run after checking the matching quick run."""
import argparse
import math
import re
from collections import defaultdict
from decimal import Decimal
from pathlib import Path
from statistics import median
from typing import NamedTuple

LIVE = 29
ARMS = "ABCD"
NAMES = ("Silo", "Bridge", "Dirt", "Deck")
ACTIONS = {"Inspect": (0,), "Adjust": range(1, 7), "Copy": (7,)}
ALLOWANCE = Decimal(2)
MOVES = (0, 1, 2, 3, 2, 1, 0, 0)


class Sample(NamedTuple):
    ticks: int
    ms: Decimal
    size: int
    server: int
    guest: int


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def number(item, name, maximum, minimum=0):
    value = item[name]
    require(re.fullmatch(r"-?[0-9]+", value) and minimum <= int(value) <= maximum,
            f"Invalid {name}={value} at row {item.get('row')}")
    return int(value)


def decimal(item, name, signed=False):
    text = item[name]
    pattern = r"-?[0-9]+(?:\.[0-9]+)?(?:[Ee][+-]?[0-9]+)?" if signed else r"[0-9]+(?:\.[0-9]{1,4})?"
    require(re.fullmatch(pattern, text), f"Invalid {name}={text} at row {item.get('row')}")
    value = Decimal(text)
    require(abs(value) < 10**10, f"Out of range {name}")
    return value


def records(path, run):
    with path.open(encoding="utf-8-sig", errors="replace") as stream:
        for line in stream:
            if "SYGround " not in line:
                continue
            msg = line.split("SYGround ", 1)[1].strip()
            fields = [word.split("=", 1) for word in msg.split() if "=" in word]
            if ["run", run] in fields:
                require(len(dict(fields)) == len(fields), "Duplicate log field")
                yield msg, dict(fields)


def read(path, run):
    samples, end, failed, copies = [], [], [], []
    completion = {}
    for msg, item in records(path, run):
        require(not end, "Record after completion")
        if msg.startswith("sample "):
            samples.append(item)
        elif msg.startswith("guest end "):
            end.append(msg)
            completion = item
        elif msg.startswith("FAIL "):
            failed.append(msg)
        elif msg.startswith("sink "):
            if item["review"] != "False":
                failed.append(msg)
            copies.append((item["row"], item["write"]))
    print("Run", run, "samples", len(samples), "failures", len(failed),
          "Busy", sum("Busy" in e for e in end), "timeouts", sum("timeout" in e for e in end))
    require(len(end) == 1 and end[0].startswith("guest end Probe complete ") and not failed and
            completion["errors"] == "0", f"Missing or unsuccessful completion for {run}")
    require(copies == [(s["row"], str(s["rule"] == "0")) for s in samples if s["step"] == "7"],
            "Missing or inconsistent Copy decisions")
    require(number(completion, "fallbacks", 1021) == sum(
        s["fallback"] == "True" and s["step"] == "0" for s in samples), "Fallback count mismatch")
    return samples


def schedule(row):
    repeat, within = divmod(row - LIVE, 32)
    load, fixture = divmod(within // 4, 4)
    return repeat, load, fixture, ARMS[(within + repeat) % 4]


def surveys(path, run, rotations):
    """Match every acquisition by row. Compare stable identities across runs."""
    signatures = {}
    seen = 0
    for msg, item in records(path, run):
        if not msg.startswith("survey "):
            continue
        row, step = LIVE + seen // 2, (0, 7)[seen % 2]
        _, _, fixture, arm = schedule(row)
        where = f"{run} {NAMES[fixture]} row {row} step {step}"
        require(item["side"] == "server" and item["row"] == str(row) and item["step"] == str(step)
                and item["fixture"] == str(fixture) and item["arm"] == arm, f"Wrong survey at {where}")
        grid, planet, support = (number(item, k, 2**63-1, -(2**63)) for k in ("grid", "planet", "support"))
        wheels, marks, terrain, deck = (number(item, k, 8) for k in ("wheels", "marks", "terrain", "deck"))
        require(grid and planet and grid != planet and item["static"] == str(fixture < 2)
                and wheels == marks == terrain + deck, f"Invalid fixture or wheel evidence at {where}")
        if fixture == 2:
            require(terrain == wheels > 0 and support == planet, f"Terrain support lost at {where}")
        elif fixture == 3:
            require(deck == wheels > 0 and support not in (0, grid, planet), f"Deck support lost at {where}")
        else:
            require(support == 0, f"Unexpected rover support at {where}")
        sig = grid, planet, support, wheels, terrain, deck
        require(signatures.setdefault(fixture, sig) == sig, f"Fixture or support changed at {where}")
        seen += 1
    require(seen == rotations * 64, f"Expected {rotations * 64} surveys for {run}, got {seen}")
    require(len({s[0] for s in signatures.values()}) == 4 and len({s[1] for s in signatures.values()}) == 1,
            "Expected four distinct fixtures on one planet")
    return signatures


def measure(rows, rotations=31):
    groups, exclusions, starts = defaultdict(list), defaultdict(set), {}
    live = [s for s in rows if number(s, "row", 1020) >= LIVE]
    if len(rows) != len(live):
        prefix = [(str(i), str(j)) for i in range(LIVE) for j in range(1 if i in (22, 28) else 8)]
        require(rotations == 31 and [(s["row"], s["step"]) for s in rows[:len(prefix)]] == prefix
                and len(rows) == len(live) + len(prefix), "Invalid combined map prefix")
    require(len(live) == rotations * 256, f"Need exactly {rotations * 256} live samples")
    for pos, item in enumerate(live):
        row, step = LIVE + pos // 8, pos % 8
        repeat, load, fixture, arm = schedule(row)
        where = f"{arm} load={load} {NAMES[fixture]} row={row} step={step}"
        require(item["row"] == str(row) and item["step"] == str(step) and item["arm"] == arm
                and item["loaded"] == str(bool(load)), f"Schedule mismatch at {where}")
        offset = decimal(item, "offset", signed=True)
        start = starts.setdefault(fixture, offset)
        require(offset == start + Decimal(MOVES[step]) / 4, f"Offset mismatch at {where}")
        if step == 0:
            fallback = item["fallback"]
            require(fallback in ("True", "False"), f"Invalid fallback at {where}")
            if fallback == "True":
                exclusions[arm].add(f"{where} ordinary fallback")
        require(item["fallback"] == fallback, f"Changed fallback at {where}")
        if number(item, "queue", 599) != load * 21:
            exclusions[arm].add(f"{where} wrong queue")
        number(item, "samples", 300000, 1)
        number(item, "reductions", 300000)
        number(item, "stop", 8192)
        number(item, "rule", 4)
        decimal(item, "peakMs")
        decimal(item, "frameMs")
        sample = Sample(number(item, "ticks", 599), decimal(item, "ms"), number(item, "bytes", 2*(4096+87)),
                        number(item, "server", 300000), number(item, "guest", 300000))
        local = arm in "CD" and 1 <= step <= 6 and fallback == "False"
        if local:
            require(sample.ticks == sample.size == sample.server == sample.guest == 0, f"Nonlocal work at {where}")
        else:
            require(sample.ticks and sample.size, f"Missing remote timing at {where}")
        if arm == "A" or step in (0, 7):
            require(sample.server > 0, f"Missing server terrain work at {where}")
        if (arm != "D" or step != 0) and sample.guest:
            raise ValueError(f"Unexpected guest sampling at {where}")
        if arm == "D" and step == 0 and fallback == "False":
            require(sample.guest > 0, f"Missing guest sampling at {where}")
        if arm == "B" and 1 <= step <= 6 and sample.server:
            exclusions[arm].add(f"{where} repeated terrain work")
        groups[arm, load, fixture, step].append(sample)
    return groups, exclusions, starts


def p95(values):
    return sorted(values)[math.ceil(len(values) * .95) - 1]


def stats(values):
    return median(values), p95(values), max(values)


def summarize(groups):
    print("arm load fixture step cold_ticks median_ticks p95_ticks max_ticks cold_ms median_ms p95_ms max_ms",
          "warm_bytes warm_server_calls warm_guest_calls")
    for (arm, load, fixture, step), samples in sorted(groups.items()):
        cold, warm = samples[0], samples[1:]
        print(arm, load, NAMES[fixture], step, cold.ticks, *stats([s.ticks for s in warm]),
              cold.ms, *stats([s.ms for s in warm]), sum(s.size for s in warm),
              sum(s.server for s in warm), sum(s.guest for s in warm))


def differences(old, new):
    ticks = median(a.ticks - b.ticks for a, b in zip(old, new))
    ms = median(a.ms - b.ms for a, b in zip(old, new))
    tail_ticks = p95([s.ticks for s in new]) - p95([s.ticks for s in old])
    tail_ms = p95([s.ms for s in new]) - p95([s.ms for s in old])
    return ticks, ms, tail_ticks, tail_ms


def compare(groups, arm, other, require_win=()):
    safe = True
    for action, steps in ACTIONS.items():
        for load in range(2):
            wins = 0
            for fixture in range(4):
                def warm(a):
                    return [s for step in steps for s in groups[a, load, fixture, step][1:]]
                ticks, ms, tail_ticks, tail_ms = differences(warm(other), warm(arm))
                where = f"{arm} vs {other} {action} load={load} {NAMES[fixture]}"
                print(where, "paired savings ticks/ms", ticks, ms, "p95 increases ticks/ms", tail_ticks, tail_ms)
                if tail_ticks > 0 or tail_ms > ALLOWANCE:
                    safe = False
                    print("Reject", where, "p95 regression")
                if arm == "B" and (ticks < 0 or ms < -ALLOWANCE):
                    safe = False
                    print("Reject", where, "median regression")
                if ticks >= 1 and 60 * (ms + ALLOWANCE) >= 1000:
                    wins += 1
                elif action in require_win:
                    print("No full update saved", where)
            if action in require_win and wins < 3:
                safe = False
                print("Reject", arm, "vs", other, action, "load", load, "only", wins, "of four fixtures won")
    return safe


def decide(groups, excluded):
    require(not excluded.get("A"), "Invalid baseline " + str(excluded.get("A")))
    for load in range(2):
        for fixture in range(4):
            for repeat in range(31):
                def calls(arm):
                    return sum(groups[arm, load, fixture, step][repeat].server for step in range(8))
                if calls("B") >= calls("A"):
                    excluded["B"].add(f"B vs A load={load} {NAMES[fixture]} repeat={repeat} no query saving")
    for arm, reasons in sorted(excluded.items()):
        for reason in sorted(reasons):
            print("Reject", arm, reason)
    if not compare(groups, "B", "A") or excluded.get("B"):
        print("C and D require a qualified B")
        return "A"
    c = all((compare(groups, "C", "A"), compare(groups, "C", "B", ("Adjust",)), not excluded.get("C")))
    d = all((compare(groups, "D", "A"), compare(groups, "D", "B", ("Adjust",) if c else ("Inspect", "Adjust")),
             not c or compare(groups, "D", "C", ("Inspect",)), not excluded.get("D")))
    return "D" if d else "C" if c else "B"


def analyze(guest, server, run, quick_run=None, quick_guest=None, quick_server=None):
    quick = quick_run or run
    require(quick_run != run, "Quick and timing must have different run IDs")
    _, issues, offsets = measure(read(quick_guest or guest, quick), 1)
    require(not issues, f"Quick failed {dict(issues)}")
    expected = surveys(quick_server or server, quick, 1)
    print("Quick passed with 256 actions and 64 verified surveys")
    if not quick_run:
        return
    groups, excluded, starts = measure(read(guest, run))
    require(offsets == starts, "Starting offsets changed since quick")
    actual = surveys(server, run, 31)
    for fixture in expected:
        require(actual[fixture] == expected[fixture], f"{NAMES[fixture]} changed since quick")
    summarize(groups)
    winner = decide(groups, excluded)
    print("Timing candidate only", winner)
    print("Loaded local steps bypass 21 queued updates. Check idle results, parity, lifecycle, Copy and hitches.")
    return winner


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("guest", type=Path)
    parser.add_argument("server", type=Path)
    parser.add_argument("run")
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--quick-only", action="store_true")
    mode.add_argument("--quick-run")
    parser.add_argument("--quick-guest", type=Path)
    parser.add_argument("--quick-server", type=Path)
    args = parser.parse_args()
    try:
        analyze(args.guest, args.server, args.run, args.quick_run, args.quick_guest, args.quick_server)
    except (ValueError, KeyError, ArithmeticError, OSError) as exc:
        parser.error(str(exc))
