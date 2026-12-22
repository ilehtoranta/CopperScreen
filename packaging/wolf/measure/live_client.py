"""Linux client for a dedicated, paired Moonlight Qt and Wolf test display."""
from contextlib import contextmanager, ExitStack
import json
import os
import re
import subprocess as sp
import time

import numpy as np

import analyze
import gamepad

IMAGE = "localhost/copperscreen-wolf:local"
WIDTH = 32  # Capture a vertical slice, avoiding a full desktop recording.


def command(*args, timeout=10):
    return sp.check_output(args, timeout=timeout, text=True, stderr=sp.PIPE).strip()


def wait_for(check, seconds, description):
    deadline = time.monotonic() + seconds
    last = ""
    while time.monotonic() < deadline:
        try:
            result = check()
            if result:
                return result
        except sp.CalledProcessError as error:
            last = (error.stderr or error.stdout or "")[-400:]
        time.sleep(0.5)
    raise RuntimeError(f"Timed out waiting for {description}. {last}")


def display_mode():
    modes = re.findall(r"^\s+(\d+)x(\d+)\s+[^\n*]*?(\d+\.\d+)\*", command("xrandr", "--current"), re.M)
    if len(modes) != 1:
        raise RuntimeError("Use one active X11 monitor with a reported refresh rate")
    w, h, hz = modes[0]
    return int(w), int(h), float(hz)


class Screen:
    def __init__(self, *, mouse=True):
        from Xlib import display
        self.dpy = display.Display()
        if mouse and not self.dpy.has_extension("XTEST"):
            self.dpy.close()
            raise RuntimeError("XTEST is required on the test display")
        self.root = self.dpy.screen().root
        self.pid_atom = self.dpy.intern_atom("_NET_WM_PID")

    def focused(self, pid):
        window = self.dpy.get_input_focus().focus
        while hasattr(window, "get_full_property") and window != self.root:
            prop = window.get_full_property(self.pid_atom, 0)
            if prop:
                return window if prop.value[0] == pid else None
            window = window.query_tree().parent
        return None

    def close_window(self, pid):
        from Xlib.protocol import event
        window = self.focused(pid)
        if window:
            window.send_event(event.ClientMessage(window=window, client_type=self.dpy.intern_atom("WM_PROTOCOLS"),
                              data=(32, [self.dpy.intern_atom("WM_DELETE_WINDOW"), 0, 0, 0, 0])))
            self.dpy.sync()

    def sample(self, x, height):
        from Xlib import X
        data = self.root.get_image(x, 0, WIDTH, height, X.ZPixmap, 0xffffffff).data
        if len(data) != WIDTH * height * 4:
            raise RuntimeError("Use a 24-bit X11 screen with 32-bit pixel storage")
        return np.frombuffer(data, np.uint8).reshape(height, WIDTH, 4)[:, :, 1]

    def click(self, pid):
        from Xlib import X
        from Xlib.ext import xtest
        window = self.focused(pid)
        if not window:
            raise RuntimeError("Moonlight lost focus")
        pointer = window.query_pointer()
        rect = window.get_geometry()
        if (not pointer.same_screen or not (0 <= pointer.win_x < rect.width and 0 <= pointer.win_y < rect.height)
                or pointer.mask & X.Button1Mask):
            raise RuntimeError("Pointer outside Moonlight or already pressed")
        try:
            start = time.time_ns()
            xtest.fake_input(self.dpy, X.ButtonPress, 1)
            self.dpy.sync()
            acknowledged = time.time_ns()
            time.sleep(0.2)
        finally:
            xtest.fake_input(self.dpy, X.ButtonRelease, 1)
            self.dpy.sync()
        if not self.focused(pid):
            raise RuntimeError("Moonlight lost focus during a press")
        return start, acknowledged, time.time_ns()


def locate(image):
    """Find two permanent guard bars, allowing for borders and desktop chrome."""
    column = np.median(image[:, WIDTH//2-4:WIDTH//2+5], axis=1)
    edges = np.flatnonzero(np.diff(np.r_[False, column > 150, False])).reshape(-1, 2)
    bars = [(a, b) for a, b in edges if b - a >= 5]
    # A lit flash can look like the bottom guard. Prefer the outermost pair.
    for i, (a, b) in enumerate(bars):
        for c, d in reversed(bars[i+1:]):
            step = (d - a) / 16
            if step >= 5 and max(abs(b-a-step), abs(d-c-step)) <= max(2, 0.15 * step):
                strip = (WIDTH//2, int(a), int(d))
                if analyze.read_bands(image, strip) is not None:
                    return strip
    return None


def ready(screen, pid, x, height):
    if not screen.focused(pid):
        return None
    image = screen.sample(x, height)
    strip = locate(image)
    if strip:
        a = analyze.read_bands(image, strip)
        time.sleep(0.12)
        b = analyze.read_bands(screen.sample(x, height), strip)
        if b and not a[1] and not b[1] and 1 <= (b[0] - a[0]) % 256 <= 20:
            return strip


def stop(child):
    if child.poll() is None:
        child.terminate()
        try:
            child.wait(timeout=5)
        except sp.TimeoutExpired:
            child.kill()
            child.wait(timeout=5)


@contextmanager
def audio_sink():
    name = f"copperscreen_live_{os.getpid()}"
    module = command("pactl", "load-module", "module-null-sink", "sink_name=" + name,
                     "rate=48000", "channels=2")
    try:
        yield name
    finally:
        command("pactl", "unload-module", module)


def routed(sink, pid):
    def devices(kind):
        return json.loads(command("pactl", "--format=json", "list", kind))
    sinks = {s["index"] for s in devices("sinks") if s["name"] == sink and not s["mute"]}
    streams = [s for s in devices("sink-inputs") if s["sink"] in sinks]
    return (len(streams) == 1 and not streams[0]["corked"] and not streams[0]["mute"]
            and streams[0]["channel_map"] == "front-left,front-right"
            and str(streams[0]["properties"].get("application.process.id")) == str(pid))


def containers(context):
    return command("docker", "--context", context, "ps", "--no-trunc", "--filter",
                   "ancestor=" + IMAGE, "--format", "{{.ID}}").splitlines()


def check_wolf(context, spec):
    ids = containers(context)
    if not ids:
        return None
    if len(ids) != 1:
        raise RuntimeError("Ambiguous Wolf session")
    result = command("docker", "--context", context, "exec", "--user", "retro", ids[0],
                     "check-copperscreen", "--probe", timeout=15)
    actual = json.loads(result.splitlines()[-1])
    for key in ("standard", "fps", "width", "height", "audio", "latest"):
        if actual[key] != spec[key]:
            raise RuntimeError(f"Wolf {key} mismatch: expected {spec[key]}, got {actual[key]}")
    image = command("docker", "--context", context, "inspect", "--format", "{{.Image}}", ids[0])
    return dict(container=ids[0], image=image, **actual)


def pad_inventory(context, wolf):
    result = command("docker", "--context", context, "exec", "--user", "retro", wolf["container"],
                     "check-copperscreen", "--probe", "--pad-state", timeout=15)
    current = json.loads(result.splitlines()[-1])
    pads = current.pop("pads")
    if current != {key: value for key, value in wolf.items() if key not in ("container", "image")}:
        raise RuntimeError("CopperScreen session changed during gamepad trial")
    return pads


@contextmanager
def stream(options, spec, screen, sink, folder):
    if containers(options.context):
        raise RuntimeError("A CopperScreen Wolf session is already running. Use an idle dedicated host.")
    args = moonlight_args(options, spec)
    with (folder / "moonlight.log").open("xb") as log:
        player = sp.Popen(args, stdout=log, stderr=sp.STDOUT,
                          env=dict(os.environ, PULSE_SINK=sink, SDL_AUDIODRIVER="pulseaudio",
                                   SDL_AUDIO_DRIVER="pulseaudio", SDL_VIDEODRIVER="x11"))
        try:
            yield player
        finally:
            try:
                if player.poll() is None:
                    screen.close_window(player.pid)
                    try:
                        player.wait(timeout=10)
                    except sp.TimeoutExpired:
                        pass
            finally:
                stop(player)
            wait_for(lambda: not containers(options.context), 30, "Wolf to end its test session")


def moonlight_args(options, spec):
    args = [options.moonlight, "stream", options.host, spec["app"], "--fps", str(spec["fps"]),
            "--resolution", f"{spec['width']}x{spec['height']}", "--display-mode", "borderless",
            "--video-codec", options.codec, "--bitrate", str(options.bitrate), "--audio-config", "stereo",
            "--no-absolute-mouse", "--no-mouse-buttons-swap", "--quit-after"]
    if options.input == "gamepad":
        # Moonlight must remove the controller bit from its active pad mask.
        args.append("--multi-controller")
    return args


def ffmpeg_output(path, epoch, duration):
    # Both devices use av_gettime(). Keep their start skew and remove just
    # one common epoch. Never rebase each stream to its own first packet.
    # X11 timestamps are in microseconds. Preserve them in NUT so bursts
    # cannot collapse onto the same millisecond tick in Matroska.
    # The analyzer reads sequentially. NUT's optional seek index can
    # repeat a keyframe across sync points even with distinct packet PTS.
    return ["-map", "0:v:0", "-map", "1:a:0", "-vf", f"setpts=PTS-{epoch}/TB,format=gray",
            "-af", f"asetpts=PTS-{epoch}/TB", "-fps_mode:v", "passthrough",
            "-enc_time_base:v", "1/1000000", "-c:v", "ffv1", "-threads:v", "1",
            "-c:a", "pcm_s16le", "-write_index", "0", "-avoid_negative_ts", "disabled", "-t", str(duration), str(path)]


def recorder_args(path, epoch, duration, spec, sink):
    # Use Pulse's normal 50 ms read size to absorb startup latency jitter.
    # This only batches monitor reads. Keep device timestamps and all PCM.
    fragment_bytes = 48000 * 2 * 2 // 20
    return ["ffmpeg", "-hide_banner", "-nostdin", "-loglevel", "warning", "-n", "-copyts",
            "-thread_queue_size", "512", "-f", "x11grab", "-draw_mouse", "0",
            "-framerate", str(spec["display_hz"]), "-video_size", f"{WIDTH}x{spec['height']}",
            "-i", f"{os.environ['DISPLAY']}+{spec['x']},0",
            "-thread_queue_size", "512", "-f", "pulse", "-wallclock", "1",
            "-sample_rate", "48000", "-channels", "2", "-fragment_size", str(fragment_bytes),
            "-i", sink + ".monitor", *ffmpeg_output(path, epoch, duration)]


def schedule(seconds, count):
    # Reproducible phase variation, keeping the matching windows disjoint.
    return [seconds * (i + 0.5) / count + (((i * 37) % 97) - 48) / 500 for i in range(count)]


def capture(options, spec, folder, player, screen, sink, strip, pad=None):
    epoch = time.time_ns() // 10**9
    start = time.monotonic()
    offset = time.time() - start
    duration = options.seconds + 4
    args = recorder_args(folder / "capture.nut", epoch, duration, spec, sink)
    events = []
    with (folder / "ffmpeg.log").open("xb") as log, (folder / "input.jsonl").open("x") as trace:
        recorder = sp.Popen(args, stdout=log, stderr=sp.STDOUT)
        try:
            def check():
                if player.poll() is not None or not screen.focused(player.pid):
                    raise RuntimeError("Moonlight closed or lost focus during capture")
                if abs(time.time() - time.monotonic() - offset) > 0.005:
                    raise RuntimeError("Client wall clock changed during capture")

            for target in schedule(options.seconds, options.presses):
                deadline = epoch + 2 + target - offset
                while (remaining := deadline - time.monotonic()) > 0:
                    check()
                    if recorder.poll() is not None:
                        raise RuntimeError("Early recorder exit. Inspect ffmpeg.log")
                    time.sleep(min(remaining, 0.25))
                check()
                state = analyze.read_bands(screen.sample(spec["x"], spec["height"]), strip)
                if state is None or state[1] or (pad and state[2]):
                    raise RuntimeError("Probe absent or button still held before press")
                down, ack, up = pad.click() if pad else screen.click(player.pid)
                event = dict(down_ns=down, up_ns=up,
                             pts_seconds=(down - epoch * 10**9) / 10**9)
                event["submitted_ns" if pad else "acknowledged_ns"] = ack
                trace.write(json.dumps(event) + "\n")
                trace.flush()
                events.append(event)
                if not 0 <= ack - down <= 5_000_000:
                    raise RuntimeError("Input dispatch exceeded 5 ms")
            while recorder.poll() is None:
                check()
                if time.monotonic() - start > duration + 12:
                    raise RuntimeError("Recorder timeout")
                time.sleep(0.1)
            check()
            if recorder.returncode:
                raise RuntimeError("Recorder failed. Inspect ffmpeg.log")
        finally:
            stop(recorder)
    return dict(epoch=epoch, events=events, duration=duration, strip=strip)


def record(options, spec, folder):
    width, height, hz = display_mode()
    if hz < 0.99 * spec["fps"]:
        raise RuntimeError("Display refresh below requested stream rate")
    spec.update(width=width, height=height, display_hz=hz, x=width//2 - WIDTH//2)
    screen = Screen(mouse=options.input == "mouse")
    try:
        with audio_sink() as sink, stream(options, spec, screen, sink, folder) as player, ExitStack() as cleanup:
            def alive(probe):
                if player.poll() is not None:
                    raise RuntimeError("Moonlight exited. Inspect moonlight.log")
                return probe()

            wolf = wait_for(lambda: alive(lambda: check_wolf(options.context, spec)), 90, "Wolf probe and stereo")
            wait_for(lambda: alive(lambda: routed(sink, player.pid)), 20, "Moonlight stereo on the test sink")

            def detect():
                return ready(screen, player.pid, spec["x"], height)

            strip = wait_for(lambda: alive(detect), 60, "moving guest pattern in focused Moonlight")
            pad = None
            if options.input == "gamepad":
                trace = cleanup.enter_context((folder / "gamepad.jsonl").open("x"))
                pad = gamepad.Gamepad(screen, player.pid, spec, strip, lambda: pad_inventory(options.context, wolf), trace)
                cleanup.callback(pad.close)
                pad.prepare()
            time.sleep(options.warmup)
            strip = wait_for(lambda: alive(detect), 5, "guest pattern after warmup")
            if display_mode() != (width, height, hz):
                raise RuntimeError("Probe or display mode changed during warmup")
            if pad:
                pad.strip = strip
                pad.wait_pad(True)
            evidence = capture(options, spec, folder, player, screen, sink, strip, pad)
            if pad:
                evidence["recovery"] = pad.recover()
            if (check_wolf(options.context, spec) != wolf or not routed(sink, player.pid)
                    or display_mode() != (width, height, hz)):
                raise RuntimeError("Wolf session, Moonlight audio or display changed during capture")
            return dict(wolf=wolf, **evidence)
    finally:
        screen.dpy.close()
