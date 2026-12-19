"""Summarize callback order and raw observations. Never infer paste or window focus."""
import argparse
from collections import Counter
import csv
from pathlib import Path

BASE = "seq ms event mode input tick draw frame previews".split()
SAMPLE = ("previous current delta x y meter body camera first zoom distance hud chat cursor "
          "screen shift ctrl alt joystick look left right copy paste escape slot0 builder "
          "reload lookBind pasteBind").split()
MODES = {"select", "adjust", "b", "measure"}
ENDS = {"stop", "limit", "unload"}
COUNTERS = ("input", "tick", "draw")
CONTEXT = "meter body camera first hud chat cursor screen shift ctrl alt joystick look builder".split()
BUTTONS = "left right copy paste escape slot0".split()
BINDINGS = "reload lookBind pasteBind".split()


def read_rows(stream):
    rows = csv.reader(stream, delimiter="\t", quoting=csv.QUOTE_NONE)
    if next(rows, []) != BASE + SAMPLE:
        raise ValueError("unrecognized trace header")
    counts = Counter()
    end = mode = None
    ms = previews = 0
    for seq, fields in enumerate(rows, 1):
        row = dict(zip(BASE + SAMPLE, fields))
        kind = row.get("event")
        if len(fields) != len(BASE) + (len(SAMPLE) if kind == "input" else 0):
            raise ValueError(f"wrong width at row {seq}")
        if (end or (seq == 1) != (kind == "start") or
                kind not in {*COUNTERS, *ENDS, "start", "mode", "pause", "mark",
                             "existing", "add", "closing", "remove"}):
            raise ValueError(f"unexpected event {kind} at row {seq}")
        if kind in ("start", "mode"):
            mode = row["mode"]
        if mode not in MODES or row["mode"] != mode:
            raise ValueError(f"invalid trial at row {seq}")
        counts[kind] += 1
        previews += int(kind in ("existing", "add")) - int(kind == "remove")
        if (int(row["seq"]) != seq or int(row["ms"]) < ms or previews < 0 or
                int(row["previews"]) != previews or (kind == "closing" and not previews) or
                any(int(row[key]) != counts[key] for key in COUNTERS)):
            raise ValueError(f"inconsistent sequence at row {seq}")
        ms = int(row["ms"])
        if kind in ENDS:
            end = kind
        yield row
    if not end or not counts["input"]:
        raise ValueError("incomplete or empty recording")


def wheel_flags(last, previous, current, delta):
    flags = []
    if last is not None and last != previous:
        flags.append("discontinuity")
    if previous and current == 0:
        flags.append("ambiguous-zero")
    if current - previous != delta:
        flags.append("delta-mismatch")
    return flags


def analyze(stream, emit=print):
    events, samples, deltas, flags = Counter(), Counter(), Counter(), Counter()
    intervals = {key: Counter() for key in ("tick", "draw")}
    last = None
    preview_start = None
    complete_intervals = 0
    preview_events = []
    for r in read_rows(stream):
        kind = r["event"]
        events[kind] += 1
        prefix = (f"#{r['seq']} {r['ms']}ms {r['mode']} i{r['input']} "
                  f"t{r['tick']} d{r['draw']} p{r['previews']}")
        if kind != "input":
            if kind in ("add", "existing", "closing", "remove"):
                preview_events.append(kind)
                if kind == "add" and r["previews"] == "1":
                    preview_start = r["input"]
                # This observes the entire set becoming empty, not individual grid lifetimes.
                if last and kind == "remove" and r["previews"] == "0" and preview_start == r["input"]:
                    complete_intervals += 1
            if kind not in COUNTERS:
                emit(prefix + " " + kind)
            continue

        # Only the following input establishes the other end of the interval.
        if complete_intervals:
            flags["preview-between-inputs"] += complete_intervals
            emit(prefix + f" preview-between-inputs={complete_intervals}")
            complete_intervals = 0
        samples[r["mode"], r["meter"]] += 1
        if last:
            for key, counts in intervals.items():
                counts[int(r[key]) - int(last[key])] += 1
        prev, cur, delta = (int(r[k]) for k in ("previous", "current", "delta"))
        issues = wheel_flags(int(last["current"]) if last else None, prev, cur, delta)
        flags.update(issues)
        if delta:
            deltas[r["mode"], delta] += 1
        parts = []
        if preview_events:
            parts.append("since-input=" + ",".join(preview_events))
            preview_events.clear()
        if delta or issues or not last or (int(last["previous"]) and last["current"] == "0"):
            parts.append(f"{prev}->{cur} delta={delta} xy={r['x']},{r['y']}")
            parts.extend(issues)
        for key in CONTEXT + BUTTONS + list(BINDINGS):
            if not last or r[key] != last[key] or (key in BUTTONS and r[key] == "2"):
                parts.append(f"{key}={r[key]}")
        if not last or delta or any(last[k] != r[k] for k in ("zoom", "distance")):
            parts.append(f"fov={r['zoom']} distance={r['distance']}")
        if parts:
            emit(prefix + " " + " ".join(parts))
        last = r
    emit(f"Callbacks {dict(events)}")
    emit(f"Inputs by (trial, meter equipped) {dict(samples)}")
    emit(f"Nonzero raw deltas by (trial, units) {dict(deltas)}")
    for key, counts in intervals.items():
        emit(f"{key} callbacks between successive inputs {dict(counts)}")
    emit(f"Observations {dict(flags)}")
    return flags


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trace", type=Path)
    args = parser.parse_args()
    with args.trace.open(encoding="utf-8-sig", newline="") as stream:
        analyze(stream)
