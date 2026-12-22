"""Paired Windows Moonlight client. Capture and dispatch share one QPC origin."""
from contextlib import ExitStack, contextmanager
from fractions import Fraction
import json
from queue import Queue, Full
from threading import Thread
import subprocess as sp
import time

import av
import numpy as np

import analyze
import gamepad
import live_client as client
import windows_io as native


def status(path):
    try:
        data = json.loads(path.read_text())
    except FileNotFoundError:
        return None
    if data["source"] != "CopperScreen/6":
        raise RuntimeError("Unexpected session file")
    return data


def verify(state, spec, opts, previous=None):
    if (not state or not state["active"] or not state["focused"]
            or state.get("audio", 10) != spec["audio"]
            or state.get("latest", 0) != spec.get("latest", 0)
            or any(state[k] != spec[k] for k in ("standard", "width", "height", "fps"))
            or state["display"][:2] != [spec["width"], spec["height"]]
            or state["display"][2] < spec["fps"] * 0.99):
        raise RuntimeError("Sunshine probe, focus, display or stream request mismatch")
    if previous and (state["session"] != previous["session"] or state["pid"] != previous["pid"]
                     or state["sequence"] < previous["sequence"]):
        raise RuntimeError("Sunshine session changed")
    if opts.require_nvenc:
        rows = state["nvenc"] or []
        if (len(rows) != 1 or rows[0]["fps"] <= 0 or rows[0]["codec"] != opts.codec
                or any(rows[0][key] != spec[key] for key in ("width", "height"))):
            raise RuntimeError("Expected one active matching Sunshine NVENC session")
    return state


class Pad(gamepad.Gamepad):
    inventory = "Sunshine DS4"
    inventory_event = "sunshine"

    def available(self, pad):
        # Windows HID enumeration establishes presence. Guest edges prove delivery.
        return pad["product"] in (0x05c4, 0x09cc)

    def __init__(self, path, *args):
        super().__init__(*args)
        self.path = path

    def attach(self):
        self.focus()
        self.device = native.Xbox(self.path)
        self.log("attached")
        self.wait_pad(True)

    def fire(self, pressed):
        self.device.update(0x1000 if pressed else 0)

    def right(self, pressed):
        self.device.update(8 if pressed else 0)


class Writer:
    def __init__(self, mux, spec):
        self.mux = mux
        self.video = mux.add_stream("ffv1", rate=spec["display_hz"])
        ctx = self.video.cctx
        ctx.width, ctx.height, ctx.pix_fmt = client.WIDTH, spec["height"], "gray"
        ctx.thread_count, ctx.time_base = 1, Fraction(1, 1000)
        self.audio = mux.add_stream("pcm_f32le", rate=48000)
        self.audio.cctx.layout = "stereo"
        mux.start_encoding()
        self.end = None

    def image(self, stamp, pixels):
        frame = av.VideoFrame.from_ndarray(pixels, format="gray")
        frame.time_base = Fraction(1, 1000)
        frame.pts = round((stamp - self.origin) / 10**6)
        self.mux.mux(self.video.encode(frame))

    def sound(self, stamp, pcm):
        start = (stamp - self.origin) / 10**9
        if self.end is None and abs(start) > 0.05:
            raise RuntimeError("WASAPI missing at start or QPC origin mismatch")
        if self.end is not None and abs(start - self.end) > 0.002:
            raise RuntimeError("WASAPI packet gap")
        self.end = start + len(pcm) / (8 * 48000)
        samples = np.frombuffer(pcm, np.float32).reshape(1, -1)
        frame = av.AudioFrame.from_ndarray(samples, format="flt", layout="stereo")
        frame.sample_rate, frame.time_base = 48000, Fraction(1, 48000)
        frame.pts = round(start * 48000)
        self.mux.mux(self.audio.encode(frame))

    def finish(self, duration):
        if self.end is None or abs(self.end - duration) > 0.05:
            raise RuntimeError("Incomplete WASAPI loopback")
        self.mux.mux(self.video.encode())
        self.mux.mux(self.audio.encode())


@contextmanager
def encoder(writer, threaded):
    """Keep FFV1 and disk work off the loopback sampler. Never drop a strip."""
    def write(stamp, pixels, packets):
        writer.image(stamp, pixels)
        for packet in packets:
            writer.sound(*packet)

    if not threaded:
        yield write
        return
    pending = Queue(maxsize=120)
    failures = []

    def consume():
        try:
            while (item := pending.get()) is not None:
                write(*item)
        except BaseException as error:
            failures.append(error)

    def submit(*item):
        if failures:
            raise failures[0]
        try:
            pending.put_nowait(item)
        except Full as error:
            raise RuntimeError("Capture encoder backlog exceeded 120 strips") from error

    worker = Thread(target=consume, name="capture-mux")
    worker.start()
    try:
        yield submit
    finally:
        while worker.is_alive():
            try:
                pending.put(None, timeout=0.1)
                break
            except Full:
                continue
        worker.join()
        if failures:
            raise failures[0]


class FocusLost(RuntimeError):
    pass


def capture(opts, spec, folder, player, screen, strip, pad, *, audio_source=None):
    events = []
    targets = iter(client.schedule(opts.seconds, opts.presses))
    target = 2 + next(targets)
    duration = opts.seconds + 4
    def button(pressed):
        if pad:
            pad.fire(pressed)
        else:
            screen.mouse(player.pid, pressed)

    with av.open(str(folder / "capture.mkv"), "w", options={"avoid_negative_ts": "disabled"}) as mux, \
            (folder / "input.jsonl").open("x") as trace, ExitStack() as stack:
        writer = Writer(mux, spec)
        submit = stack.enter_context(encoder(writer, audio_source is not None))
        audio = stack.enter_context((audio_source or native.loopback)())
        writer.origin = origin = native.qpc()
        down = None
        index = 0
        try:
            while True:
                due = origin + round(index * 10**9 / spec["display_hz"])
                if (delay := due - native.qpc()) > 0:
                    time.sleep(delay / 10**9)
                if player.poll() is not None:
                    raise RuntimeError("Moonlight closed")
                if not screen.focused(player.pid):
                    raise FocusLost(f"Probe lost focus at {(native.qpc()-origin)/1e9:.3f} s")
                pixels = screen.sample(spec["x"], spec["height"])
                stamp = native.qpc()
                elapsed = (stamp - origin) / 10**9
                if down is not None and stamp - down >= 200_000_000:
                    button(False)
                    event = dict(down_ns=down, submitted_ns=ack, up_ns=native.qpc(),
                                 pts_seconds=(down - origin) / 10**9)
                    down = None
                    events.append(event)
                    trace.write(json.dumps(event) + "\n")
                    trace.flush()
                elif down is None and elapsed >= target:
                    state = analyze.read_bands(pixels, strip)
                    if not screen.focused(player.pid):
                        raise FocusLost(f"Probe lost focus before input at {elapsed:.3f} s")
                    if state is None or state[1] or state[2]:
                        raise RuntimeError("Expected neutral probe in focused Moonlight")
                    before = native.qpc()
                    button(True)
                    down, ack = before, native.qpc()
                    if ack - down > 5_000_000:
                        raise RuntimeError("Input dispatch exceeded 5 ms")
                    target = 2 + next(targets, float("inf"))
                submit(stamp, pixels, list(audio.drain()))
                if elapsed >= duration:
                    break
                index += 1
                if audio_source and stamp >= origin + round(index * 10**9 / spec["display_hz"]):
                    raise RuntimeError(f"Missed capture deadline at {elapsed:.3f} s")
            stack.close()
            writer.finish(duration)
        finally:
            if down is not None:
                button(False)
    return dict(events=events, duration=duration, strip=strip, qpc_origin_ns=origin,
                input_reference="client ViGEm A dispatch" if pad else "client SendInput dispatch")


@contextmanager
def stream(opts, spec, folder, screen):
    with (folder / "moonlight.log").open("xb") as log:
        player = sp.Popen(client.moonlight_args(opts, spec), stdout=log, stderr=sp.STDOUT)
        try:
            yield player
        finally:
            if player.poll() is None:
                try:
                    screen.close_window(player.pid)
                    player.wait(timeout=12)
                except sp.TimeoutExpired:
                    raise RuntimeError("Moonlight did not quit cleanly. End the host session before retrying.")
                finally:
                    client.stop(player)


def record(opts, spec, folder):
    width, height, hz = native.display()
    if hz < 0.99 * spec["fps"]:
        raise RuntimeError("Client refresh below stream rate")
    spec.update(width=width, height=height, display_hz=hz, x=(width - client.WIDTH)//2)
    old = status(opts.status)
    if old and old["active"]:
        time.sleep(2)
        if status(opts.status) != old:
            raise RuntimeError("Existing live probe. Start with an idle host.")
    with ExitStack() as stack:
        screen = native.Screen()
        stack.callback(screen.grabber.close)
        player = stack.enter_context(stream(opts, spec, folder, screen))

        def detect():
            if player.poll() is not None:
                raise RuntimeError("Moonlight exited. Check pairing and moonlight.log")
            return client.ready(screen, player.pid, spec["x"], height)

        strip = client.wait_for(detect, 90, "moving guest pattern in foreground Moonlight")
        first = status(opts.status)
        if not first or old and old["session"] == first["session"]:
            raise RuntimeError("No new Sunshine session")
        time.sleep(1.6)
        def current():
            return verify(status(opts.status), spec, opts, first)

        if current()["sequence"] <= first["sequence"]:
            raise RuntimeError("Stale host status")
        pad = None
        if opts.input == "gamepad":
            trace = stack.enter_context((folder / "gamepad.jsonl").open("x"))
            pad = Pad(opts.vigem_client, screen, player.pid, spec, strip, lambda: current()["pads"], trace)
            stack.callback(pad.close)
            pad.prepare()
        time.sleep(opts.warmup)
        strip = client.wait_for(detect, 5, "guest pattern after warmup")
        if pad:
            pad.strip = strip
            pad.wait_pad(True)
        start = current()
        evidence = capture(opts, spec, folder, player, screen, strip, pad)
        end = current()
        if end["sequence"] <= start["sequence"] or native.display() != (width, height, hz):
            raise RuntimeError("Stale host status or changed client display")
        if pad:
            evidence["recovery"] = pad.recover()
        return dict(sunshine=dict(start=start, end=end), **evidence)
