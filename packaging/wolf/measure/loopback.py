"""Single-PC Sunshine and headless Moonlight. No desktop capture or local input injection."""
import argparse
from collections import deque
from contextlib import contextmanager, ExitStack
import csv
import ctypes as c
import gc
from statistics import median
from ctypes.wintypes import RECT
from pathlib import Path
import sys
import time

import av
import numpy as np

import live
import live_client as client
import moonlight_core as core
import windows_client as win
from windows_io import awake, capture_scheduling, decoder_scheduling, display, foreground, qpc, user


class PlayoutClock:
    """Map received sample positions to QPC without consulting the guest or video."""

    def __init__(self):
        self.samples = self.correction = self.peak = self.raw_peak = self.slew = 0
        self.anchor = None
        self.window = []
        self.history = []

    def packet(self, actual, count):
        if self.anchor is None:
            self.anchor = actual
        elapsed = round(self.samples * 1e9 / 48000)
        raw = actual - self.anchor - elapsed
        residual = raw - self.correction
        self.peak = max(self.peak, abs(residual))
        self.raw_peak = max(self.raw_peak, abs(raw))
        if self.peak > 30_000_000:
            raise RuntimeError(f"Decoded audio clock error {residual / 1e6:.2f} ms at {elapsed / 1e9:.3f} s")
        stamp = self.anchor + elapsed + self.correction
        self.window.append(raw)
        self.samples += count
        if self.samples >= (len(self.history) + 1) * 48000:
            offset = median(self.window)
            self.history.append(offset / 1e6)
            self.window.clear()
            # Smooth the median over four seconds and limit slew to 250 ppm.
            self.slew = max(-250000, min(250000, (offset - self.correction) / 4))
        self.correction += round(self.slew * count / 48000)
        return stamp

    def report(self):
        drift = None
        if len(self.history) >= 60:
            drift = float(np.polyfit(np.arange(len(self.history)), self.history, 1)[0] * 60)
        return dict(raw_offset_ms_by_second=self.history, raw_drift_ms_per_minute=drift,
                    raw_peak_ms=self.raw_peak / 1e6, correction_ms=self.correction / 1e6,
                    residual_peak_ms=self.peak / 1e6)


def decoder_latency(events, presses, strip):
    """First decoded mouse response during each hold, before display sampling."""
    if len(events) != len(presses):
        raise RuntimeError("Decoder input trace count mismatch")
    delays = []
    for event, pictures in zip(events, presses):
        down = event["down_ns"]
        response = next((stamp for _, stamp, gray in pictures
                         if down <= stamp <= event["up_ns"]
                         and (state := client.analyze.read_bands(gray, strip)) and state[1]), None)
        delays.append(None if response is None else (response - down) / 1e6)
    observed = [ms for ms in delays if ms is not None]
    return dict(per_press_ms=delays, count=len(observed),
                median_ms=median(observed) if observed else None)


class Receiver:
    def __init__(self, lib, spec):
        self.lib, self.spec = lib, spec
        self.h264 = av.CodecContext.create("h264", "r")
        self.h264.thread_count = 1
        self.opus = av.CodecContext.create("libopus", "r")
        self.opus.layout = "stereo"
        self.opus.sample_rate = 48000
        self.resample = av.AudioResampler(format="flt", layout="stereo", rate=48000)
        self.warmup = deque(maxlen=200)
        self.received = 0
        self.picture = self.error = self.pending = None
        self.window = None
        self.frames = 0
        self.paced = False
        self.max_age_ns = 25_000_000
        self.presses = self.hold = None
        self.clock = PlayoutClock()

    def terminated(self, code):
        self.error = RuntimeError(f"Moonlight terminated ({code})")

    def video(self, unit):
        try:
            entry = unit.contents.head
            parts = []
            while entry:
                parts.append(c.string_at(entry.contents.data, entry.contents.length))
                entry = entry.contents.next
            packet = b"".join(parts)
            if len(packet) != unit.contents.length:
                raise RuntimeError("Incomplete Moonlight video unit")
            for frame in self.h264.decode(av.Packet(packet)):
                if (frame.width, frame.height) != (self.spec["width"], self.spec["height"]):
                    raise RuntimeError("Unexpected decoded dimensions")
                x = self.spec["x"]
                plane = frame.planes[0]
                gray = np.ndarray((frame.height, frame.width), np.uint8, plane, strides=(plane.line_size, 1))
                # Publish a consistent pair across the decoder and sampler threads.
                previous = self.picture[0] if self.picture else None
                pixels = gray[:, x:x+client.WIDTH].copy()
                decoded = (self.frames + 1, qpc(), pixels)
                self.picture = (decoded, previous)
                hold = self.hold
                if hold is not None and len(hold) < 32:
                    hold.append(decoded)
                self.frames += 1
            return 0
        except Exception as exc:
            self.error = exc
            return -1

    def audio(self, data, size):
        try:
            if not data or size <= 0:
                raise RuntimeError("Missing Opus packet")
            frame, = self.opus.decode(av.Packet(c.string_at(data, size)))
            frame, = self.resample.resample(frame)
            if frame.format.name != "flt" or frame.sample_rate != 48000 or len(frame.layout.channels) != 2:
                raise RuntimeError("Expected packed stereo float at 48 kHz")
            stamp = qpc()
            queue = self.pending
            # Only this callback updates the warmup positions. Project prior
            # decode times to the first recorded sample without buffering PCM.
            if queue is None:
                self.warmup.append((stamp, self.received))
            else:
                if self.warmup:
                    if len(self.warmup) >= 20:
                        self.clock.anchor = round(median(
                            t + (self.received - pos) * 1e9 / 48000 for t, pos in self.warmup))
                    self.warmup.clear()
                queue.append((stamp, bytes(memoryview(frame.planes[0])[:frame.samples * 8])))
            self.received += frame.samples
        except Exception as exc:
            self.error = exc

    @contextmanager
    def track(self):
        with capture_scheduling():
            self.pending = deque()
            try:
                yield self
            finally:
                self.pending = None

    def drain(self):
        while self.pending:
            actual, pcm = self.pending.popleft()
            yield self.clock.packet(actual, len(pcm) // 8), pcm

    def poll(self):
        if self.error:
            raise self.error

    def focused(self, pid):
        self.poll()
        hwnd = foreground(pid)
        return hwnd if self.window is None or hwnd == self.window else None

    def reset_pacing(self, count, strip, button):
        self.paced = (self.spec["audio"] == 2 and (self.spec["standard"] == "ntsc" or self.spec.get("pal_burst", False))
                          and self.spec["fps"] == self.spec["display_hz"] == 60 and button == "mouse")
        # One PAL field at most. Never sleep to fill a buffer.
        self.max_age_ns = 20_000_000 if self.spec.get("pal_burst") else 25_000_000
        self.latest_markers, self.strip = [], strip
        self.shown = self.last_latest = count
        self.latest_skipped = 0
        self.deferred = self.skipped = self.extra_ns = self.ticks = 0

    def sample(self, x, height):
        self.poll()
        newest, previous = self.picture
        now = qpc()
        if now - newest[1] > 500_000_000:
            raise RuntimeError("Stale Moonlight picture")
        if not self.paced:
            return newest[2]
        # Absorb a two-picture burst, never replay a consumed picture or build
        # a backlog. Expire the older picture after the profile-specific age limit.
        chosen = newest
        if previous and previous[0] > self.shown and now - previous[1] <= self.max_age_ns:
            chosen = previous
            self.deferred += 1
            self.extra_ns += newest[1] - previous[1]
            # After selection only. Retain the alternative marker, never use
            # signal contents to select a frame.
            if self.spec.get("pal_burst"):
                self.latest_markers.append((self.ticks, client.analyze.read_bands(newest[2], self.strip)))
        self.skipped += max(0, chosen[0] - self.shown - 1)
        self.latest_skipped += max(0, newest[0] - self.last_latest - 1)
        self.last_latest = newest[0]
        self.shown = chosen[0]
        self.ticks += 1
        return chosen[2]

    def mouse(self, pid, down):
        if down and not self.focused(pid):
            raise win.FocusLost("CopperScreen lost focus before dispatch")
        if self.presses is not None:
            self.hold = [] if down else None
            if down:
                self.presses.append(self.hold)
        if self.lib.LiSendMouseButtonEvent(7 if down else 8, 1):
            raise RuntimeError("Moonlight mouse dispatch failed")


class RemotePad:
    def __init__(self, lib):
        self.lib = lib
        if lib.LiSendControllerArrivalEvent(0, 1, 1, 0xffff, 0):
            raise RuntimeError("Controller arrival failed")

    def update(self, mask, active=1):
        if self.lib.LiSendMultiControllerEvent(0, active, mask, 0, 0, 0, 0, 0, 0):
            raise RuntimeError("Controller dispatch failed")

    def close(self):
        self.update(0, 0)


class Pad(win.Pad):
    def attach(self):
        self.focus()
        self.device = RemotePad(self.screen.lib)
        self.log("attached")
        self.wait_pad(True)


def guarded_capture(folder, retries, attempt, recover):
    """Keep interrupted evidence separate. Never join partial clocks or retry unrelated errors."""
    interruptions = []
    for index in range(retries + 1):
        try:
            result = attempt()
        except win.FocusLost as error:
            invalid = folder / f"interrupted-{index + 1}"
            invalid.mkdir()
            for name in ("capture.mkv", "input.jsonl"):
                path = folder / name
                if path.exists():
                    path.rename(invalid / name)
            entry = dict(status="INVALID", reason=str(error), folder=invalid.name)
            live.save(invalid / "result.json", entry)
            interruptions.append(entry)
            if index == retries:
                raise
            print("Focus lost. Waiting for the same probe before a full restart.", flush=True)
            recover()
        else:
            result["focus_interruptions"] = interruptions
            return result


def record(opts, spec, folder):
    width, height, hz = display()
    if hz < 0.99 * spec["fps"]:
        raise RuntimeError("Host refresh below requested stream rate")
    spec.update(width=width, height=height, x=(width-client.WIDTH)//2, display_hz=hz,
                transport="Moonlight localhost", audio_clock="48 kHz QPC warm median v2 (250 ppm limit)",
                sampler="MMCSS Capture")
    lib = core.load(opts.dll)
    host = core.Local(opts.identity)
    receiver = Receiver(lib, spec)
    old = win.status(opts.status)
    with ExitStack() as stack:
        stack.enter_context(awake())
        app, server, cfg, url = host.launch(lib, spec, opts.bitrate)
        stack.callback(host.cancel, app)
        core.start(lib, server, cfg, url, receiver)
        stack.callback(lib.LiStopConnection)

        def fresh():
            receiver.poll()
            state = win.status(opts.status)
            if (state and state["active"] and state["focused"] and receiver.picture
                    and (not old or state["session"] != old["session"])):
                return state

        first = client.wait_for(fresh, 90, "new foreground Sunshine probe")
        receiver.pid = first["pid"]
        # Windows can cascade launches. Sample inside the guest, left of the sidebar.
        rect = RECT()
        hwnd = foreground(receiver.pid)
        if not hwnd or not user.GetWindowRect(c.c_void_p(hwnd), c.byref(rect)):
            raise RuntimeError("Probe window unavailable")
        receiver.window = hwnd
        center = rect.left + (rect.right - rect.left) * 35 // 100
        if not client.WIDTH <= center < width - client.WIDTH:
            raise RuntimeError("Probe window outside capture")
        spec["x"] = center - client.WIDTH // 2

        def current():
            state = win.status(opts.status)
            # NVML periodically reports zero FPS for one sample on a live
            # encoder. Allow a fresh reading only for the same encoder.
            rows = state.get("nvenc") if state and opts.require_nvenc else None
            if rows and len(rows) == 1 and rows[0]["fps"] == 0:
                def updated():
                    new = win.status(opts.status)
                    if not new or new["session"] != first["session"] or not new["focused"]:
                        raise RuntimeError("Probe changed during NVENC refresh")
                    enc = new["nvenc"] or []
                    if len(enc) != 1 or any(enc[0][k] != rows[0][k] for k in ("pid", "gpu", "id")):
                        raise RuntimeError("Encoder changed during NVENC refresh")
                    if new["sequence"] > state["sequence"] and enc[0]["fps"] > 0:
                        return new
                state = client.wait_for(updated, 3, "positive NVENC sample")
            return win.verify(state, spec, opts, first)

        def detect():
            return client.ready(receiver, receiver.pid, spec["x"], height)

        strip = client.wait_for(detect, 60, "moving decoded markers")
        def warmed():
            state = fresh()
            return (state and state["sequence"] > first["sequence"]
                    and (not opts.require_nvenc or any(e["fps"] for e in state["nvenc"] or [])))

        client.wait_for(warmed, 15, "host heartbeat and requested encoder telemetry")
        current()
        def position():
            # A local desktop cursor can start outside the guest window.
            if not receiver.focused(receiver.pid):
                raise win.FocusLost("Focus lost before pointer positioning")
            if lib.LiSendMousePositionEvent(center, (strip[1] + strip[2]) // 2, width, height):
                raise RuntimeError("Moonlight pointer positioning failed")
        if opts.input == "mouse":
            position()
        pad = None
        if opts.input == "gamepad":
            trace = stack.enter_context((folder / "gamepad.jsonl").open("x"))
            pad = Pad(None, receiver, receiver.pid, spec, strip, lambda: current()["pads"], trace)
            stack.callback(pad.close)
            pad.prepare()
        time.sleep(opts.warmup)
        strip = client.wait_for(detect, 5, "decoded pattern after warmup")
        if pad:
            pad.strip = strip
            pad.wait_pad(True)
        def recover():
            receiver.paced = False
            receiver.presses = receiver.hold = None
            def stable():
                if not receiver.focused(receiver.pid):
                    return False
                for _ in range(20):
                    time.sleep(0.1)
                    if not receiver.focused(receiver.pid):
                        return False
                return detect() == strip
            client.wait_for(stable, 90, "original foreground probe and advancing neutral markers")
            current()
            bounds = RECT()
            if (not user.GetWindowRect(c.c_void_p(hwnd), c.byref(bounds)) or bytes(bounds) != bytes(rect)
                    or display() != (width, height, hz)):
                raise RuntimeError("Probe geometry changed during interruption")
            position()
            time.sleep(opts.warmup)
            if detect() != strip:
                raise RuntimeError("Probe moved or lost focus during recovery")

        def attempt():
            start = current()
            count = receiver.frames
            receiver.clock = PlayoutClock()
            receiver.presses = [] if opts.input == "mouse" else None
            receiver.reset_pacing(count, strip, opts.input)
            gc.collect()
            with ExitStack() as capture_scope:
                # The recorder, audio and video callbacks share the Python GIL.
                # Bound the switch interval only while running the sampler.
                priority = capture_scope.enter_context(decoder_scheduling())
                capture_scope.callback(sys.setswitchinterval, sys.getswitchinterval())
                sys.setswitchinterval(min(0.001, sys.getswitchinterval()))
                spec.update(client_priority_class=priority, switch_ms=sys.getswitchinterval() * 1000)
                if gc.isenabled():
                    gc.disable()
                    capture_scope.callback(gc.enable)
                data = win.capture(opts, spec, folder, receiver, receiver, strip, pad, audio_source=receiver.track)
            if receiver.presses is not None:
                data["decoder_input"] = decoder_latency(data["events"], receiver.presses, strip)
                receiver.presses = None
            if spec.get("pal_burst"):
                if not receiver.paced:
                    raise RuntimeError("PAL burst recovery requires a 60 Hz display")
                data["sample_ticks"] = receiver.ticks
                data["latest_markers"] = receiver.latest_markers
            if receiver.paced:
                data["video_queue"] = dict(deferred_ticks=receiver.deferred,
                                           latest_only_skipped_pictures=receiver.latest_skipped,
                                           skipped_pictures=receiver.skipped,
                                           mean_extra_age_ms=receiver.extra_ns / receiver.ticks / 1e6)
            return dict(data, decoded_frames=receiver.frames-count, start=start)

        evidence = guarded_capture(folder, opts.focus_retries, attempt, recover)
        start = evidence.pop("start")
        end = current()
        if end["sequence"] <= start["sequence"] or display() != (width, height, hz):
            raise RuntimeError("Stale Sunshine session or changed host display")
        evidence.update(input_reference="Moonlight protocol " + opts.input + " dispatch",
                        audio_max_skew_ms=receiver.clock.raw_peak / 1e6,
                        playout=receiver.clock.report(),
                        sunshine=dict(start=start, end=end))
        if "prediction" in spec:
            # The supervisor samples an atomic desktop report every 750 ms.
            # Cross a fresh heartbeat after capture, then fence the slower lane.
            mode = spec["prediction"]
            def completed():
                state = current()
                if state["sequence"] <= end["sequence"]:
                    return None
                delta = prediction_delta(mode, start, state)
                if delta["edges"] != 2 * opts.presses or evidence["decoder_input"]["count"] != opts.presses:
                    raise RuntimeError("Missing or unexpected probe transitions")
                if state["prediction"]["fields"] <= end["prediction"]["fields"]:
                    return None
                if all(w["Confirmed"] >= end["prediction"]["fields"] for w in state["prediction"]["workers"]):
                    return state, delta
            prediction_delta(mode, start, end)
            checked, delta = client.wait_for(completed, 5, "confirmed prediction workers")
            evidence["sunshine"]["checked"] = checked
            if getattr(opts, "pal_comparison", False) and (
                    hz != 60 or len(checked["prediction"]["cpus"]) != 4 or delta["early_presses"] is None):
                raise RuntimeError("Phase 22 requires 60 Hz and four-core press telemetry")
            if spec["latest"] in (3, 4):
                if (hz != 60 or len(checked["prediction"]["cpus"]) != 4
                        or delta["missing_samples"] is None
                        or not all(s["prediction"].get("palRefill") for s in (start, end, checked))):
                    raise RuntimeError("Expected Phase 23 PAL refill on four cores and a 60 Hz desktop")
            if spec["latest"] == 4:
                delta.update(guard_metrics(start, end, checked))
            if delta["missing_samples"] not in (0, None):
                raise RuntimeError("Audio queue underrun during prediction trial")
            evidence["prediction"] = delta
        if pad:
            evidence["recovery"] = pad.recover()
        receiver.poll()
        return evidence


def guard_metrics(start, end, checked):
    if not all(s["prediction"].get("guarded") for s in (start, end, checked)):
        raise RuntimeError("Missing Phase 25 host guard")
    a, b = start["prediction"], checked["prediction"]
    counts = {key: b[key] - a[key] for key in
              ("publishedFrames", "presentedFrames", "protectedFields", "inputRefills")}
    if min(counts.values()) < 0 or not counts["publishedFrames"] or not counts["presentedFrames"]:
        raise RuntimeError("Invalid host presentation counters")
    return counts


def prediction_delta(mode, start, end):
    for state in (start, end):
        report = state.get("prediction")
        if (not report or report["mode"] != mode or report["pid"] != state["pid"]
                or report["error"] or report["fields"] <= 0):
            raise RuntimeError(f"Missing or invalid prediction report: {report}")
    a, b = start["prediction"], end["prediction"]
    cpus = b["cpus"]
    if (a["pid"] != b["pid"] or cpus != a["cpus"] or len(cpus) not in (3, 4) or len(set(cpus)) != len(cpus) or
            any([w["Cpu"] for w in r["workers"]] != (cpus[1:] if mode == "parallel" else [])
                for r in (a, b))):
        raise RuntimeError("Prediction workers changed")
    delta = {key: b[key] - a[key] for key in ("fields", "hits", "alternate", "edges")}
    if not (0 <= delta["alternate"] <= delta["hits"] <= delta["fields"] and delta["edges"] > 0
            and delta["fields"] > 0 and bool(delta["hits"]) == (mode == "parallel")):
        raise RuntimeError(f"Invalid prediction coverage: {delta}")
    for before, after in zip(a["workers"], b["workers"]):
        if any(after[k] <= before[k] for k in ("Confirmed", "Built")):
            raise RuntimeError("Prediction worker stalled")
    matches = sum(y["Matched"] - x["Matched"] for x, y in zip(a["workers"][1:], b["workers"][1:]))
    if not 0 <= delta["alternate"] <= delta["edges"] or matches < 0:
        raise RuntimeError("Invalid transition counters")
    presses = b.get("earlyPresses", 0) - a.get("earlyPresses", 0)
    if not 0 <= presses <= delta["alternate"]:
        raise RuntimeError("Invalid early press count")
    missing = b["missingSamples"] - a["missingSamples"] if "missingSamples" in b else None
    return dict(prediction=mode, missing_samples=missing, early_presses=presses if "earlyPresses" in a else None, processors=",".join(map(str, cpus)), toggle_matches=matches,
                transition_ready_pct=round(100 * delta["alternate"] / delta["edges"], 3), **delta)


def matrix_for(opts):
    if getattr(opts, "pal_comparison", False):
        # Keep the application PAL throughout. Reverse order on alternate repeats.
        matrix = []
        for i in range(opts.repeat):
            arms = [(50, 0), (60, 0), (60, 1)]
            for fps, latest in (arms[::-1] if i % 2 else arms):
                spec = next(live.cases([50], [f"a2-v{latest}"], 1))
                spec.update(fps=fps, prediction="parallel", app=spec["app"] + " parallel",
                            label=f"pal50-a2-v{latest}-{i+1}-stream{fps}-loopback-mouse-parallel")
                matrix.append(spec)
        return matrix
    matrix = list(live.cases(opts.fps, opts.policy, opts.repeat))
    for spec in matrix:
        if spec["standard"] == "pal" and opts.pal_transport:
            spec["fps"] = opts.pal_transport
            spec["label"] += f"-stream{opts.pal_transport}"
        spec["label"] += "-loopback-" + opts.input
        if getattr(opts, "pal_burst", False):
            spec["pal_burst"] = True
            spec["label"] += "-burst"
    if not getattr(opts, "prediction", None):
        return matrix
    modes = ["ordinary", "parallel"] if opts.prediction == "both" else [opts.prediction]
    return [dict(spec, prediction=mode, app=spec["app"] + " " + mode, label=spec["label"] + "-" + mode)
            for i, spec in enumerate(matrix)
            for mode in (modes[::-1] if (i // (len(opts.fps) * len(opts.policy))) % 2 else modes)]


def compare_predictions(folder):
    """Subtract the matching control within each repeat, even in reversed runs."""
    with (folder / "summary.csv").open(newline="") as stream:
        rows = list(csv.DictReader(stream))
    comparisons = []
    for i in range(0, len(rows), 2):
        pair = {row["prediction"]: row for row in rows[i:i+2]}
        if set(pair) != {"ordinary", "parallel"}:
            raise ValueError("Incomplete prediction pair")
        a, b = pair["ordinary"], pair["parallel"]
        label = a["label"].removesuffix("-ordinary")
        if (b["label"] != label + "-parallel" or "INVALID" in (a["status"], b["status"])
                or any(a[k] != b[k] for k in ("processors", "display_hz", "stream_fps", "presses"))):
            raise ValueError("Incompatible prediction pair")
        metrics = ("input_median_ms", "input_p95_ms", "decoder_input_median_ms", "changes_per_second",
                   "field_p95_ms", "longest_hold_ms", "unobserved")
        comparisons.append(dict(label=label, parallel_minus_ordinary={
            key: round(float(b[key]) - float(a[key]), 6) for key in metrics}))
    live.save(folder / "comparisons.json", comparisons)


def main(argv):
    if argv[:1] == ["run"]:
        opts = live.parse(argv, windows=True, loopback=True)
        status = live.run(opts, matrix_for(opts), record)
        if opts.prediction == "both" and status != 2:
            try:
                compare_predictions(opts.out)
            except ValueError as error:
                print("INVALID comparison", error, flush=True)
                return 2
        return status
    parser = argparse.ArgumentParser(description=__doc__, epilog="Use run --help for measurements")
    parser.add_argument("action", choices=["pair"])
    parser.add_argument("--dll", type=Path, required=True)
    parser.add_argument("--identity", type=Path, required=True)
    opts = parser.parse_args(argv)
    core.pair(core.load(opts.dll), opts.identity)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
