"""Verify Phase 15–19 raw samples and emit CSV without upgrading host status."""
import csv
import json
import math
import statistics
import sys
from pathlib import Path


def stats(values):
    a = sorted(values)
    if not all(math.isfinite(x) and x >= 0 for x in a):
        raise ValueError("Invalid sample")
    return dict(Median=statistics.median(a), P95=a[math.ceil(.95 * len(a)) - 1], Max=a[-1])


def summarize(report):
    p = report["Persistent"]
    samples = p["Samples"]
    budget = report["FieldBudgetMs"]
    if not report["ReplayVerified"] or len(samples) != report["Count"] or not samples:
        raise ValueError("Incomplete replay")
    # Independent schedule for the signal disk's mouse and joystick transitions.
    edges = {6, 15, 33, 44}
    for i, row in enumerate(samples, report["Warmup"]):
        if (row["Index"] != i or row["Restored"] != (i % 64 in edges)
                or row["Rejected"] != ((i + 1) % 64 in edges)):
            raise ValueError(f"Incorrect recovery sequence at {i}")
        if not row["Restored"] and any(row[k][m] for k in ("SaveCopy", "WorkerRestore")
                                       for m in ("Ms", "Allocated")):
            raise ValueError("Unexpected checkpoint on reuse")
    if (p["TerminalRepair"] != samples[-1]["Rejected"]
            or p["Rejected"] != sum(r["Rejected"] for r in samples)
            or p["CorrectAndReady"] != sum(not r["Rejected"] and r["BranchReadyMs"] <= budget for r in samples)):
        raise ValueError("Incorrect prediction totals")

    for name in ("Reuse", "Recovery"):
        rows = [r for r in samples if r["Restored"] == (name == "Recovery")]
        if not rows:
            continue
        summary = dict(Count=len(rows), OwnerLate=sum(r["OwnerField"]["Ms"] > budget for r in rows),
                       WorkerLate=sum(r["BranchReadyMs"] > budget for r in rows),
                       ReadyMs=stats(r["BranchReadyMs"] for r in rows),
                       OwnerAllocated=stats(r["OwnerField"]["Allocated"] for r in rows),
                       WorkerAllocated=stats(sum(r[k]["Allocated"] for k in ("WorkerRestore", "WorkerFields", "FrameCopy"))
                                             for r in rows))
        for key, field in (("OwnerMs", "OwnerField"), ("SaveCopyMs", "SaveCopy"),
                           ("RestoreMs", "WorkerRestore"), ("FieldsMs", "WorkerFields")):
            summary[key] = stats(r[field]["Ms"] for r in rows)
        if summary != p["Groups"][name]:
            raise ValueError(f"Inconsistent {name} summary")
        result = dict(path=name, rejected=sum(r["Rejected"] for r in rows),
                      correct_on_time=sum(not r["Rejected"] and r["BranchReadyMs"] <= budget for r in rows))
        for key, value in summary.items():
            if isinstance(value, dict):
                result.update({key + k: v for k, v in value.items()})
            else:
                result[key] = value
        yield result


def paced(report):
    p = report["Paced"]
    a = p["Samples"]
    if not report["ReplayVerified"] or len(a) != report["Count"] or not a:
        raise ValueError("Incomplete paced replay")
    budget = report["FieldBudgetMs"]
    edges = {6, 15, 33, 44}
    recovery = []
    pending = None
    for j, r in enumerate(a):
        i = report["Warmup"] + j
        edge = i % 64 in edges
        received = r["Received"]
        if (r["Index"] != i or r["Edge"] != edge or not -1 <= received <= i
                or r["Restored"] != (edge and j > 0 and a[j-1]["ReadyMs"] is not None)):
            raise ValueError(f"Bad paced sequence at {i}")
        if edge:
            pending = i
        selected = r["Choice"] == "Predicted"
        if selected and pending is not None:
            recovery.append(i - pending)
            pending = None
        choice = ("Edge" if edge else "Missing" if received < 0 else
                  "Stale" if received != i else "Predicted" if selected else "Late")
        if (choice != r["Choice"] or (received == i and r["ReadyMs"] is None)
                or (selected and r["ReadyMs"] > budget + .0002)
                or (choice == "Late" and r["ReadyMs"] < budget - .0002)
                or r["WrongPicture"] != (selected and (i+1) % 64 in edges)):
            raise ValueError(f"Bad presentation choice at {i}")
    totals = dict(Fallbacks=sum(r["Choice"] != "Predicted" for r in a),
                  Incorrect=sum(r["WrongPicture"] for r in a),
                  OwnerLate=sum(r["StartSlipMs"] + r["Owner"]["Ms"] > budget for r in a),
                  Restores=sum(r["Restored"] for r in a),
                  Stale=sum(0 <= r["Received"] < r["Index"] for r in a))
    if any(p[k] != v for k, v in totals.items()):
        raise ValueError("Inconsistent paced totals")
    if p["ForcedStall"] and any(r["Choice"] == "Predicted" for r in a[:3]):
        raise ValueError("Worker stall did not fall back")
    result = dict(Count=len(a), Edges=sum(r["Edge"] for r in a), **totals,
                  CorrectPredicted=len(a)-p["Fallbacks"]-p["Incorrect"],
                  SkippedPredictions=sum(r["ReadyMs"] is None for r in a),
                  Recovered=len(recovery))
    for key, values in (
            ("RecoveryFields", recovery),
            ("OwnerMs", [r["Owner"]["Ms"] for r in a]),
            ("DecisionSlipMs", [r["DecisionSlipMs"] for r in a]),
            ("CheckpointMs", [r["Checkpoint"]["Ms"] for r in a if r["ReadyMs"] is not None]),
            ("RestoreMs", [r["Restore"]["Ms"] for r in a if r["Restored"]])):
        metrics = stats(values) if values else dict(Median=None, P95=None, Max=None)
        result.update({key+k: v for k, v in metrics.items()})
    yield result


def buttons(i, changed):
    period, t = divmod(i, 64)
    if not changed or period < 5:
        return int(6 <= t < 15) | (16 if 33 <= t < 44 else 0)
    mouse, fire = 3 + period * 7 % 13, 29 + period * 5 % 11
    return int(0 <= t-mouse < 3 + period % 9) | (16 if 0 <= t-fire < 6 + period % 12 else 0)


def forecasts(actual, bit):
    # Independent replay using transition positions and completed intervals.
    start = None
    previous = 0
    lengths, examples = {}, []
    for i, mask in enumerate(actual):
        state = mask & bit
        if previous != state:
            if start is not None:
                span = i - start
                if lengths.get(previous) != span:
                    lengths[previous] = span
                    examples.clear()
                examples.append(previous)
                examples = examples[-4:]
            start = i
            previous = state
        age = 0 if start is None else i - start + 1
        if state in examples and age > lengths[state]:
            examples.clear()
        yield state ^ bit if examples.count(state) >= 2 and age == lengths[state] else state


def transitions(report):
    if not report["ReplayVerified"] or len(report["Runs"]) != 4:
        raise ValueError("Incomplete comparison")
    seen, final = set(), {}
    for run in report["Runs"]:
        trace, policy = run["Trace"], run["Policy"]
        if (trace not in ("Regular", "Changed") or policy not in ("Hold", "Adaptive")
                or (trace, policy) in seen):
            raise ValueError("Bad comparison pair")
        seen.add((trace, policy))
        key = (run["FinalStateSha256"], run["FinalCycle"])
        if final.setdefault(trace, key) != key:
            raise ValueError("Final states differ between policies")
        p = run["Paced"]
        rows = p["Samples"]
        start = report["Warmup"]
        if len(rows) != report["Count"] or not rows:
            raise ValueError("Bad sample count")
        inputs = [buttons(i, trace == "Changed") for i in range(start + len(rows) + 1)]
        adaptive = policy == "Adaptive"
        guesses = [m | f for m, f in zip(forecasts(inputs, 1), forecasts(inputs, 16))] if adaptive else inputs
        previous, built = p["PreviousPresented"], p["PreviousBuilt"]
        if previous not in (start-1, start) or guesses[start-1] != p["PreviousForecast"]:
            raise ValueError("Invalid warmup boundary")
        for i, r in enumerate(rows, start):
            correction = guesses[i-1] != inputs[i]
            received = r["Received"]
            used = r["Choice"] == "Predicted"
            budget = report["FieldBudgetMs"]
            bad = guesses[i] != inputs[i+1]
            choice = (("Correction" if adaptive else "Edge") if correction else
                      "Missing" if received < 0 else "Stale" if received != i else
                      "Predicted" if used else "Late")
            if (r["Index"] != i or r["Actual"] != inputs[i] or r["Forecast"] != guesses[i]
                    or r["Edge"] != (inputs[i] != inputs[i-1]) or r["WrongForecast"] != bad
                    or r["Restored"] != (correction and built) or r["WrongPicture"] != (bad and used)
                    or r["Choice"] != choice or not -1 <= received <= i
                    or (received == i and r["ReadyMs"] is None)
                    or (used and r["ReadyMs"] > budget + .0002)
                    or (choice == "Late" and r["ReadyMs"] < budget - .0002)
                    or r["Presented"] != i + used or r["Step"] != i + used - previous
                    or (p["ForcedStall"] and i < start+3 and used)):
                raise ValueError(f"Bad {trace}/{policy} sample at {i}")
            previous, built = r["Presented"], r["ReadyMs"] is not None
        totals = dict(ForecastErrors=sum(r["WrongForecast"] for r in rows),
                      Incorrect=sum(r["WrongPicture"] for r in rows),
                      Fallbacks=sum(r["Choice"] != "Predicted" for r in rows),
                      Restores=sum(r["Restored"] for r in rows),
                      Stale=sum(0 <= r["Received"] < r["Index"] for r in rows),
                      Repeated=sum(r["Step"] == 0 for r in rows),
                      Skipped=sum(r["Step"] == 2 for r in rows),
                      OwnerLate=sum(r["StartSlipMs"] + r["Owner"]["Ms"] > budget for r in rows))
        if any(p[k] != v for k, v in totals.items()):
            raise ValueError("Invalid comparison totals")
        # Counterfactual for selection only. Every speculative picture is
        # available. Corrections still have to fall back. No timing inference.
        ideal = [i + (guesses[i-1] == inputs[i]) for i in range(start-1, start+len(rows))]
        steps = [b-a for a, b in zip(ideal, ideal[1:])]
        yield dict(trace=trace, policy=policy, Count=len(rows), **totals,
                   CorrectPredicted=len(rows)-totals["Fallbacks"]-totals["Incorrect"],
                   FalsePress=sum(bool(guesses[i] & ~inputs[i+1] & ~inputs[i]) for i in range(start, start+len(rows))),
                   FalseRelease=sum(bool(inputs[i+1] & ~guesses[i] & inputs[i]) for i in range(start, start+len(rows))),
                   ErrorsAfterChange=sum(r["WrongForecast"] for r in rows if r["Index"]+1 >= 320),
                   EdgeRepeats=sum(r["Edge"] and r["Step"] == 0 for r in rows),
                   AllReadyRepeats=steps.count(0), AllReadySkips=steps.count(2))


def check_lanes(row, workers, rank):
    lanes = row["Lanes"]
    built, ready = row["BuiltMask"], row["ReadyMask"]
    if (len(lanes) != workers or not 0 <= built < 1 << len(row["Plan"])
            or ready < 0 or ready & ~built or bin(built).count("1") != row["Built"]
            or bin(ready).count("1") != row["Available"]):
        raise ValueError("Invalid publication mask")
    for k, lane in enumerate(lanes):
        assigned = list(range(k, len(row["Plan"]), workers))
        done = [j for j in assigned if built & (1 << j)]
        available = [j for j in assigned if ready & (1 << j)]
        adopted = rank if rank in done else -1
        if (done != assigned[:len(done)] or available != done[:len(available)]
                or lane["Built"] != len(done) or lane["Adopted"] != adopted
                or lane["Restores"] != len(done) - int(adopted >= 0)
                or bool(done) != (0 < lane["FirstStart"] <= lane["FirstFinish"])
                or (not done and (lane["FirstStart"] or lane["FirstFinish"]))):
            raise ValueError("Invalid per-worker confirmation")
    if (row["Restores"] != sum(l["Restores"] for l in lanes)
            or row["WorkerBytes"] != sum(l["WorkerBytes"] for l in lanes)):
        raise ValueError("Inconsistent worker totals")
    return ready, built


def overlap(row):
    spans = [(l["FirstStart"], l["FirstFinish"]) for l in row["Lanes"] if l["Built"]]
    return max((sum(a <= t < b for a, b in spans) for t, _ in spans), default=0)


def windows(inputs, bit):
    """Reconstruct transition windows independently from confirmed edge positions."""
    starts = []
    spans = {0: [], bit: []}
    for i, mask in enumerate(inputs):
        state = mask & bit
        if i and state != inputs[i-1] & bit:
            if starts:
                spans[bit ^ state].append(i - starts[-1])
            starts.append(i)
        age = i + 1 - (starts[-1] if starts else 0)
        lengths = spans[state]
        yield not lengths or min(lengths)-2 <= age <= max(lengths)+2


def check_recovery(row, workers, policy, last_saved=None):
    for k, lane in enumerate(row["Lanes"]):
        saved = lane["CheckpointIndex"]
        lag = row["Index"] - 1 - saved
        allowed = 3 if policy == "Windowed" and k == 0 and len(row["Plan"]) <= workers else 0
        replay = lag if lane["Built"] and lane["Adopted"] < 0 else 0
        if (saved < -1 or (saved == -1 and lane["Built"])
                or (saved >= 0 and (k >= len(row["Plan"]) or not 0 <= lag <= allowed))
                or (lane["Checkpoint"]["Allocated"] > 0) != (lag == 0)
                or lane["Replayed"] != replay or not 0 <= lane["RestoreBytes"] <= lane["WorkerBytes"]
                or bool(lane["Restores"]) != bool(lane["RestoreBytes"])):
            raise ValueError("Invalid checkpoint or recovery costs")
        if last_saved is not None and saved >= 0:
            if lag and last_saved[k] is not None and last_saved[k] != saved:
                raise ValueError("Replayed from a superseded checkpoint")
            last_saved[k] = saved


def branches(report):
    economy = report["Protocol"] == "CopperScreen.RunAhead/7"
    parallel = economy or report["Protocol"] == "CopperScreen.RunAhead/6"
    policies = ("Quad", "Adaptive") if parallel else ("Single", "Dual", "Quad", "Adaptive")
    widths = (1,)
    if parallel:
        cpus = report["workerCpus"]
        if len(cpus) not in (2, 4) or len(set(cpus + [report["ownerCpu"]])) != len(cpus)+1:
            raise ValueError("Invalid worker CPUs")
        widths = (1, 2, 4) if len(cpus) == 4 else (1, 2)
        if economy:
            policies = ("Adaptive", "Windowed")
            widths = widths[1:]
    if not report["ReplayVerified"] or len(report["Runs"]) != 2 * len(policies) * len(widths):
        raise ValueError("Incomplete branch trial")
    seen, final = set(), {}
    start = report["Warmup"] + 1
    for run in report["Runs"]:
        trace, policy, trial = run["Trace"], run["Policy"], run["Trial"]
        workers = run["Workers"] if parallel else 1
        if (trace not in ("Regular", "Changed") or policy not in policies
                or workers not in widths or (trace, policy, workers) in seen
                or (parallel and trial["WorkerCpus"] != cpus[:workers])):
            raise ValueError("Unexpected branch trial")
        seen.add((trace, policy, workers))
        key = (run["FinalStateSha256"], run["FinalCycle"])
        if final.setdefault(trace, key) != key:
            raise ValueError("Branch state mismatch")
        a = trial["Samples"]
        if not a or len(a) != report["Count"]:
            raise ValueError("Missing branch samples")
        inputs = [buttons(i, trace == "Changed") for i in range(start + len(a))]
        recent, quiet = 16, 0
        guesses = zip(forecasts(inputs[:-1], 1), forecasts(inputs[:-1], 16))
        if economy:
            m_window, f_window = list(windows(inputs, 1)), list(windows(inputs, 16))
            last_saved = [None] * workers
        for i, (mouse, fire) in enumerate(guesses, 1):
            current = inputs[i-1]
            change = current ^ (inputs[i-2] if i > 1 else 0)
            if change:
                recent, quiet = change, 0
            else:
                quiet += 1
            if i < start:
                continue
            base = [current, current ^ 16, current ^ 1, current ^ 17]
            if policy == "Windowed":
                m, f = m_window[i-1], f_window[i-1]
                plan = list(dict.fromkeys([mouse | fire, current] + [v for v, ok in
                    zip(base[1:], (f, m, f and m)) if ok]))
            elif policy == "Adaptive":
                width = 4 if quiet < 3 else 3 if quiet < 12 else 2
                plan = list(dict.fromkeys([mouse | fire, current, current ^ recent] + base))[:width]
            else:
                plan = base[:{"Single": 1, "Dual": 2, "Quad": 4}[policy]]
            r = a[i-start]
            built, ready = r["Built"], r["Available"]
            rank = plan.index(inputs[i]) if inputs[i] in plan else -1
            if parallel:
                available_mask, built_mask = check_lanes(r, workers, rank)
                if economy:
                    check_recovery(r, workers, policy, last_saved)
                    origin = r["Lanes"][0]["CheckpointIndex"]
                    if start <= origin + 1 < i and a[origin+1-start]["Lanes"][0]["CheckpointIndex"] != origin:
                        raise ValueError("Missing original primary checkpoint")
                    if trial["FullPlanControl"] and ready != len(plan):
                        raise ValueError("Cancelled work in full plan control")
            else:
                available_mask, built_mask = (1 << ready)-1, (1 << built)-1
            match = 1 << rank if rank >= 0 else 0
            if (r["Index"] != i or r["Actual"] != inputs[i] or r["Plan"] != plan
                    or not 0 <= ready <= built <= len(plan)
                    or r["Selected"] != (rank if match & available_mask else -1)
                    or r["Adopted"] != (rank if match & built_mask else -1)
                    or r["Restores"] != built - int(r["Adopted"] >= 0)
                    or (trial["ForcedStall"] and i < start+3 and ready)):
                raise ValueError(f"Bad {trace}/{policy} branch at {i}")
        totals = dict(TopCorrect=sum(r["Plan"][0] == r["Actual"] for r in a),
                      Covered=sum(r["Actual"] in r["Plan"] for r in a),
                      Hits=sum(r["Selected"] >= 0 for r in a),
                      AlternateHits=sum(r["Selected"] > 0 for r in a),
                      OwnerLate=sum(r["StartSlipMs"] + r["OwnerMs"] > report["FieldBudgetMs"] for r in a))
        if any(trial[k] != v for k, v in totals.items()):
            raise ValueError("Incorrect branch totals")
        result = dict(trace=trace, policy=policy, Count=len(a), **totals,
                      Fallbacks=len(a)-totals["Hits"], CpuCorePercent=trial["CpuCorePercent"],
                      WorkerBytes=sum(r["WorkerBytes"] for r in a),
                      Restores=sum(r["Restores"] for r in a),
                      Built=sum(r["Built"] for r in a), Available=sum(r["Available"] for r in a))
        if parallel:
            peaks = [overlap(r) for r in a]
            result.update(Workers=workers, PeakOverlap=max(peaks), ConcurrentTargets=sum(v > 1 for v in peaks),
                          NonPrefix=sum(bool(r["ReadyMask"] & (r["ReadyMask"]+1)) for r in a),
                          AllReady=sum(r["Available"] == len(r["Plan"]) for r in a),
                          CheckpointBytes=sum(l["Checkpoint"]["Allocated"] for r in a for l in r["Lanes"]))
        if economy:
            lanes = [l for r in a for l in r["Lanes"]]
            result.update(Planned=sum(len(r["Plan"]) for r in a),
                          FullPlanRestores=sum(len(r["Plan"]) for r in a)-totals["Covered"],
                          Checkpoints=sum(l["Checkpoint"]["Allocated"] > 0 for l in lanes),
                          RestoreBytes=sum(l["RestoreBytes"] for l in lanes),
                          RestoreMsSum=sum(l["RestoreMs"] for l in lanes),
                          Replayed=sum(l["Replayed"] for l in lanes),
                          MaxReplay=max(l["Replayed"] for l in lanes))
        control = economy and trial["FullPlanControl"]
        if control:
            for key in ("OwnerLate", "CpuCorePercent", "RestoreMsSum"):
                result[key] = None
        for k in ("OwnerMs", "InputToPictureMs", "StartSlipMs", "SwitchMs", "RestoreMs"):
            metrics = dict(Median=None, P95=None, Max=None) if control else stats(r[k] for r in a)
            result.update({k+q: v for q, v in metrics.items()})
        yield result


def read_series(folder):
    if folder.is_file():
        report = json.loads(folder.read_bytes())
        if report["Protocol"] != "CopperScreen.RunAhead/7" or not all(
                r["Trial"]["FullPlanControl"] and not r["Trial"]["ForcedStall"] for r in report["Runs"]):
            raise ValueError("Expected standalone allocation control")
        for row in branches(report):
            yield dict(series=folder.stem, status="ALLOCATION CONTROL ONLY", standard=report["Standard"], **row)
        return
    host = json.loads((folder / "host.json").read_bytes())
    for mode in ("ntsc", "pal"):
        report = json.loads((folder / (mode + ".json")).read_bytes())
        readers = {"CopperScreen.RunAhead/2": summarize, "CopperScreen.RunAhead/3": paced,
                     "CopperScreen.RunAhead/4": transitions, "CopperScreen.RunAhead/5": branches,
                     "CopperScreen.RunAhead/6": branches, "CopperScreen.RunAhead/7": branches}
        if (report["Protocol"] not in readers
                or host["Protocol"] != report["Protocol"]
                or report["Standard"] != mode):
            raise ValueError("Wrong protocol or standard")
        reader = readers[report["Protocol"]]
        if report["Protocol"] in ("CopperScreen.RunAhead/6", "CopperScreen.RunAhead/7"):
            ids = [report["ownerCpu"], *report["workerCpus"]]
            cores = {p["Cpu"]: p["Core"] for p in host["Topology"]}
            if (ids != host["SelectedCpus"] or len({cores[c] for c in ids}) != len(ids)
                    or host["Affinity"] != sum(1 << c for c in ids) or host["Priority"] != "Normal"
                    or any(r["Trial"]["ForcedStall"] or r["Trial"].get("FullPlanControl") for r in report["Runs"])):
                raise ValueError("Invalid parallel host or control")
        for row in reader(report):
            yield dict(series=folder.name, status=host["Status"], standard=mode, **row)


if __name__ == "__main__":
    if len(sys.argv) < 2:
        sys.exit("Usage: summarize.py run-directory-or-full-control.json [...]")
    results = [row for folder in sys.argv[1:] for row in read_series(Path(folder))]
    writer = csv.DictWriter(sys.stdout, fieldnames=results[0], lineterminator="\n")
    writer.writeheader()
    writer.writerows(results)
