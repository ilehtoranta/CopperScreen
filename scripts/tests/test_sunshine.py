"""Windows runner controls without real desktop capture, pairing or driver injection."""
from contextlib import nullcontext
import csv
import io
import json
from pathlib import Path
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

if sys.platform != "win32":
    raise unittest.SkipTest("Windows Sunshine controls")

import numpy as np
from test_wolf_measure import pattern

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "packaging/wolf/measure"))
import gamepad
import live
import probe
import sunshine
import windows_client as win


class WindowsTests(unittest.TestCase):
    def setUp(self):
        self.root = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.status = self.root / "status.json"
        self.args = ["run", "--host", "paired", "--status", str(self.status),
                     "--out", str(self.root / "trial"), "--fps", "50", "--repeat", "1",
                     "--seconds", "10", "--presses", "1", "--warmup", "0"]
        self.opts = live.parse(self.args, windows=True)
        self.spec = next(live.cases([50], self.opts.policy, 1))
        self.spec.update(width=320, height=180, x=144, display_hz=100)
        self.state = dict(source="CopperScreen/6", session="abc", active=True, focused=True, pid=9,
                          standard="pal", fps=50, width=320, height=180, display=[320, 180, 100],
                          sequence=1, nvenc=[dict(pid=8, width=320, height=180, fps=50, codec="H.264")])

    def test_fragment_and_request(self):
        disk = self.root / "stream.adf"
        disk.write_bytes(probe.build())
        exe = self.root / "with spaces.exe"
        exe.touch()
        opts = SimpleNamespace(rom=exe, exe=exe, disk=disk, status=self.status)
        base, pal, ntsc = sunshine.entries(opts)["apps"]
        # Windows TEMP can contain an 8.3 alias for the user directory.
        self.assertEqual(base["cmd"], f'"{exe.resolve()}"')
        self.assertEqual(base["working-dir"], str(exe.resolve().parent))
        self.assertNotIn("python", base["cmd"])
        opts.audio_fields = [4, 10]
        entries = sunshine.entries(opts)["apps"]
        self.assertEqual([e["name"] for e in entries[1:]], [
            "CopperScreen Probe PAL a4-v0", "CopperScreen Probe NTSC a4-v0", pal["name"], ntsc["name"]])
        self.assertIn("--fields 4", entries[1]["cmd"])
        opts.latest = True
        with self.assertRaises(ValueError):
            sunshine.entries(opts)
        opts.audio_fields = [2, 3]
        latest_entries = sunshine.entries(opts)["apps"]
        latest = latest_entries[2]
        self.assertEqual(latest_entries[4]["name"], "CopperScreen Probe NTSC a3-v1")
        self.assertEqual(latest["name"], "CopperScreen Probe NTSC a2-v1")
        self.assertIn("--fields 2 --latest", latest["cmd"])
        opts.latest = 2
        with self.assertRaises(ValueError):
            sunshine.entries(opts)
        opts.audio_fields = [2]
        _, paced = sunshine.entries(opts)["apps"]
        self.assertEqual(paced["name"], "CopperScreen Probe NTSC a2-v2")
        self.assertIn("--fields 2 --paced", paced["cmd"])
        opts.prediction, opts.probe_cpus = "parallel", "2,4,6"
        diagnostic, = sunshine.entries(opts)["apps"]
        self.assertEqual(diagnostic["name"], paced["name"] + " parallel")
        self.assertIn("--prediction parallel --probe-cpus 2,4,6", diagnostic["cmd"])
        opts.latest, opts.probe_cpus = 3, "2,4,6,8"
        refill, = sunshine.entries(opts)["apps"]
        self.assertEqual(refill["name"], "CopperScreen Probe PAL a2-v3 parallel")
        self.assertIn("--pal-refill", refill["cmd"])
        opts.latest = 4
        guard, = sunshine.entries(opts)["apps"]
        self.assertEqual(guard["name"], "CopperScreen Probe PAL a2-v4 parallel")
        self.assertIn("--pal-guard", guard["cmd"])
        for standard, fields, prediction in [("ntsc", 2, "parallel"), ("pal", 3, "parallel"),
                                               ("pal", 2, "ordinary")]:
            with self.assertRaises(ValueError):
                sunshine.title(standard, fields, 4, prediction)
        opts.latest = 3
        with self.assertRaises(ValueError):
            sunshine.title("ntsc", 2, 3, "parallel")
        for entry, fps in [(pal, 50), (ntsc, 120)]:
            standard = "pal" if fps == 50 else "ntsc"
            self.assertIn("--standard " + standard, entry["cmd"])
            env = dict(SUNSHINE_CLIENT_WIDTH="320", SUNSHINE_CLIENT_HEIGHT="180", SUNSHINE_CLIENT_FPS=str(fps),
                       SUNSHINE_APP_NAME=entry["name"], SUNSHINE_CLIENT_HDR="false",
                       SUNSHINE_CLIENT_AUDIO_CONFIGURATION="2.0")
            self.assertEqual(sunshine.request(standard, env)["fps"], fps)
            with self.assertRaises(ValueError):
                sunshine.request(standard, env, 2, True)
            if standard == "ntsc":
                paced_env = dict(env, SUNSHINE_APP_NAME=paced["name"])
                with self.assertRaises(ValueError):
                    sunshine.request(standard, paced_env, 2, 2)
                paced_env["SUNSHINE_CLIENT_FPS"] = "60"
                self.assertEqual(sunshine.request(standard, paced_env, 2, 2)["latest"], 2)
                state = sunshine.request(standard, dict(env, SUNSHINE_APP_NAME=latest["name"]), 2, True)
                self.assertEqual((state["audio"], state["latest"]), (2, 1))
            if standard == "pal":
                matched = sunshine.request("pal", dict(env, SUNSHINE_CLIENT_FPS="60"))
                self.assertEqual((matched["standard"], matched["fps"]), ("pal", 60))
            else:
                with self.assertRaises(ValueError):
                    sunshine.request("ntsc", dict(env, SUNSHINE_CLIENT_FPS="50"))
            with self.assertRaises(ValueError):
                sunshine.request(standard, dict(env, SUNSHINE_CLIENT_FPS="30"))
        disk.write_bytes(b"bad")
        with self.assertRaises(ValueError):
            sunshine.entries(opts)

    def test_host_supervisor_uses_exact_media_and_stops_publishing(self):
        disk = self.root / "stream.adf"
        disk.write_bytes(probe.build())
        exe = self.root / "CopperScreen.exe"
        exe.touch()
        rom = self.root / "Kickstart.rom"
        rom.touch()
        args = SimpleNamespace(exe=exe, rom=rom, disk=disk, standard="ntsc", status=self.status)
        child = Mock(pid=9, returncode=0)
        child.poll.side_effect = [None, 0, 0]
        with (patch.object(sunshine.sp, "Popen", return_value=nullcontext(child)) as launch,
              patch.object(sunshine, "request", return_value=dict(standard="ntsc")),
              patch.object(sunshine, "encoders", return_value=[]),
              patch.object(sunshine, "pads", return_value=[]),
              patch.object(win.native, "foreground", return_value=99),
              patch.object(win.native, "display", return_value=(320, 180, 60))):
            self.assertEqual(sunshine.host(args), 0)
        self.assertEqual(launch.call_args.args[0], [exe, "--profile", "lightweight-a500-ntsc-kickstart13",
                                                   "--kickstart", rom, "--floppy-sounds", "off", disk])
        report = win.status(self.status)
        self.assertFalse(report["active"])
        self.assertEqual(report["sequence"], 1)

    def test_session_and_nvenc(self):
        with self.assertRaisesRegex(RuntimeError, "mismatch"):
            win.verify(self.state, dict(self.spec, latest=1), self.opts)
        with self.assertRaisesRegex(RuntimeError, "mismatch"):
            win.verify(self.state, dict(self.spec, audio=4), self.opts)
        self.opts.require_nvenc = True
        sunshine.publish(self.status, self.state)
        self.assertEqual(win.verify(win.status(self.status), self.spec, self.opts), self.state)
        for bad in [dict(session="changed"), dict(focused=False), dict(fps=60), dict(sequence=0),
                    dict(nvenc=None), dict(nvenc=[]), dict(nvenc=self.state["nvenc"] * 2),
                    dict(nvenc=[dict(self.state["nvenc"][0], codec="AV1")])]:
            with self.assertRaises(RuntimeError):
                win.verify(dict(self.state, **bad), self.spec, self.opts, self.state)
        self.status.write_text("{}")
        with self.assertRaises(ValueError):
            sunshine.publish(self.status, self.state)
        self.assertEqual(self.status.read_text(), "{}")

    def test_nvenc_process_filter(self):
        import pynvml
        import psutil
        def row(pid):
            return SimpleNamespace(sessionId=1, pid=pid, hResolution=320, vResolution=180,
                                   averageFps=50, codecType=0)
        with (patch.object(psutil, "process_iter", return_value=[SimpleNamespace(pid=8, info={"name": "Sunshine.exe"})]),
              patch.object(pynvml, "nvmlInit"), patch.object(pynvml, "nvmlShutdown"),
              patch.object(pynvml, "nvmlDeviceGetHandleByIndex"),
              patch.object(pynvml, "nvmlDeviceGetCount", return_value=1),
              patch.object(pynvml, "nvmlDeviceGetEncoderSessions", return_value=[row(7), row(8)])):
            self.assertEqual([r["pid"] for r in sunshine.encoders()], [8])

    def test_windows_uses_native_policy_and_multicontroller(self):
        opts = live.parse(self.args + ["--input", "gamepad", "--vigem-client", "ViGEmClient.dll"], windows=True)
        self.assertEqual(opts.policy, ["a10-v0"])
        self.assertIn("--multi-controller", win.client.moonlight_args(opts, self.spec))
        self.assertFalse(hasattr(opts, "context"))

    def test_windows_hotplug_without_release_or_second_assignment(self):
        now = 0
        events = []
        def advance(delta):
            nonlocal now
            now += delta
        class Target:
            def __init__(self, path):
                events.append("attach")
            def update(self, mask):
                events.append(mask)
            def close(self):
                events.append("detach")
        screen = Mock()
        screen.sample.side_effect = lambda *_: pattern(int(now * 50) % 256, fire=events[-1] == 4096)
        clock = SimpleNamespace(sleep=advance, monotonic=lambda: now)
        with patch.object(win.native, "Xbox", Target), patch.object(gamepad, "time", clock):
            pad = win.Pad("dll", screen, 42, self.spec, (48, 10, 170),
                          lambda: [dict(product=0x05c4)] if pad.device else [], io.StringIO())
            pad.prepare()
            self.assertEqual(pad.recover()["status"], "PASS")
            self.assertEqual(events[-6:], [4096, "detach", "attach", 4096, 0, "detach"])

    def test_native_clock_mux_and_analysis(self):
        now = 0
        def sleep(delta):
            nonlocal now
            now += round(delta * 1e9)
        screen, player = Mock(), Mock()
        player.poll.return_value = None
        screen.sample.side_effect = lambda *_: pattern((now // 20_000_000) % 256,
            mouse=6_960_000_000 <= now < 7_160_000_000)[:, :32].copy()
        tone = np.sin(np.arange(480) * np.pi / 24) * 0.3
        def packets():
            field = now // 20_000_000
            samples = np.zeros((480, 2), np.float32)
            if field % 64 < 5:
                samples[:, (field // 64) % 2] = tone
            yield now + 30_000_000, samples.tobytes()
        def record(opts, spec, folder):
            return win.capture(opts, spec, folder, player, screen, (16, 10, 170), None)
        with (patch.object(win.native, "qpc", lambda: now),
              patch.object(win.native, "loopback", return_value=nullcontext(SimpleNamespace(drain=packets))),
              patch.object(win, "time", SimpleNamespace(sleep=sleep))):
            self.assertEqual(live.run(self.opts, [self.spec], record), 0)
        with (self.opts.out / "summary.csv").open() as f:
            row = next(csv.DictReader(f))
        self.assertEqual(float(row["audio_minus_video_ms"]), 30)
        self.assertEqual(float(row["input_p95_ms"]), 50)
        self.assertEqual(float(row["field_p95_ms"]), 20)
        self.assertEqual([call.args[1] for call in screen.mouse.call_args_list], [True, False])

    def test_focus_loss_releases_held_mouse(self):
        clock = 0
        def sleep(delta):
            nonlocal clock
            clock += round(delta * 1e9)
        screen, player = Mock(), Mock()
        player.poll.return_value = None
        screen.sample.return_value = pattern(1)[:, :32].copy()
        screen.focused.side_effect = lambda _: not screen.mouse.called
        audio = SimpleNamespace(drain=lambda: [(clock, bytes(480 * 8))])
        with (patch.object(win.native, "qpc", lambda: clock),
              patch.object(win.native, "loopback", return_value=nullcontext(audio)),
              patch.object(win, "time", SimpleNamespace(sleep=sleep)),
              self.assertRaisesRegex(RuntimeError, "lost focus")):
            win.capture(self.opts, self.spec, self.root, player, screen, (16, 10, 170), None)
        self.assertEqual([call.args[1] for call in screen.mouse.call_args_list], [True, False])

    def test_unavailable_stream_stops_before_input(self):
        with patch.object(win.native, "display", return_value=(1920, 1080, 30)), patch.object(win.native, "Screen") as screen:
            self.assertEqual(sunshine.main(self.args), 2)
            screen.assert_not_called()
        self.assertEqual(json.loads((self.opts.out / "results.json").read_text())["results"][0]["status"], "INVALID")
