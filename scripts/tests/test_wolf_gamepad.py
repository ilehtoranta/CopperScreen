"""Exercise hotplug through the same guest bands and CLI used by live trials."""
import csv
from contextlib import nullcontext
import io
import json
from pathlib import Path
import runpy
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

from test_wolf_measure import make_clip, pattern

WOLF = Path(__file__).resolve().parents[2] / "packaging/wolf"
sys.path.insert(0, str(WOLF / "measure"))
import gamepad
import live
import live_client as client


@unittest.skipUnless(sys.platform == "linux", "the evdev client layout is Linux-only")
class LinuxLayoutTests(unittest.TestCase):
    def test_device_layout_without_access_to_uinput(self):
        from evdev import ecodes as e
        with patch("evdev.UInput") as create:
            gamepad.create_device()
        capabilities, = create.call_args.args
        self.assertIn(e.BTN_SOUTH, capabilities[e.EV_KEY])
        axes = dict(capabilities[e.EV_ABS])
        self.assertEqual((axes[e.ABS_HAT0X].min, axes[e.ABS_HAT0X].max), (-1, 1))
        self.assertEqual(create.call_args.kwargs["bustype"], e.BUS_USB)


class PadTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.opts = live.parse(["run", "--host", "wolf", "--context", "rig", "--out", str(self.root / "trial"),
                                "--fps", "100", "--input", "gamepad", "--seconds", "10",
                                "--presses", "1", "--repeat", "1"])
        self.spec = next(live.cases([100], ["a4-v1"], 1))
        self.spec.update(width=1280, height=720, display_hz=100, x=624)
        self.now = 0
        self.clock = SimpleNamespace(monotonic=lambda: self.now, time_ns=lambda: int(self.now * 1e9),
                                     sleep=self.advance)
        self.enterContext(patch.object(gamepad, "time", self.clock))
        self.devices = []
        self.actions = []
        self.present = self.held = self.stuck = self.ignore_reconnect = False
        self.keep_node = self.freeze = False
        codes = SimpleNamespace(EV_KEY=1, EV_ABS=3, ABS_HAT0X=16, BTN_SOUTH=304)
        self.enterContext(patch.dict(sys.modules, {"evdev": SimpleNamespace(ecodes=codes)}))
        self.enterContext(patch.object(gamepad, "create_device", side_effect=self.connect))
        self.screen = Mock()
        self.screen.sample.side_effect = lambda x, h: pattern(0 if self.freeze else int(self.now * 50) % 256,
                                                            fire=self.held)
        self.trace = io.StringIO()
        self.pad = gamepad.Gamepad(self.screen, 42, self.spec, (48, 10, 170), self.inventory, self.trace)
        self.addCleanup(self.pad.close)

    def advance(self, seconds):
        self.now += seconds

    def inventory(self):
        return [dict(node="hidraw0", accessible=True)] if self.present else []

    def connect(self):
        def write(kind, code, value):
            self.actions.append((code, value))
            if code == 304 and (not self.ignore_reconnect or len(self.devices) == 1):
                self.held = bool(value)

        def close():
            self.actions.append(("detach", self.held))
            self.present = self.keep_node
            if not self.stuck:
                self.held = False

        self.present = True
        device = Mock()
        device.write.side_effect = write
        device.close.side_effect = close
        self.devices.append(device)
        return device

    def test_hotplug_destroys_held_pad_then_recovers_without_reassignment(self):
        self.pad.prepare()
        down, submitted, up = self.pad.click()
        self.assertEqual(down, submitted)
        self.assertAlmostEqual((up - down) / 1e9, 0.2)
        self.assertEqual(self.pad.recover()["status"], "PASS")
        self.assertEqual(len(self.devices), 2)
        for device in self.devices:
            device.close.assert_called_once()
        self.assertEqual(self.actions[-5:], [(304, 1), ("detach", True), (304, 1), (304, 0), ("detach", False)])
        self.assertIn((16, 1), self.actions)
        entries = [json.loads(line) for line in self.trace.getvalue().splitlines()]
        self.assertEqual([bool(e["pads"]) for e in entries if e["event"] == "wolf"],
                         [True, True, False, True, False])
        self.assertFalse(self.held)
        self.assertFalse(self.present)

    def test_stuck_fire_must_fail_before_replacement_can_clear_it(self):
        self.pad.prepare()
        self.stuck = True
        result = self.pad.recover()
        self.assertEqual(result["status"], "FAIL")
        self.assertIn("release on removal", result["reason"])
        self.assertEqual(len(self.devices), 1)

    def test_neutral_without_wolf_removal_is_not_hotplug(self):
        self.pad.prepare()
        self.keep_node = True
        result = self.pad.recover()
        self.assertEqual(result["status"], "FAIL")
        self.assertIn("disappear", result["reason"])
        self.assertEqual(len(self.devices), 1)

    def test_new_pad_must_actually_fire(self):
        self.pad.prepare()
        self.ignore_reconnect = True
        result = self.pad.recover()
        self.assertEqual(result["status"], "FAIL")
        self.assertIn("fire after reconnect", result["reason"])

    def test_frozen_guest_or_ambiguous_device_is_invalid(self):
        self.pad.prepare()
        self.freeze = True
        with self.assertRaisesRegex(RuntimeError, "stalled"):
            self.pad.recover()
        self.assertFalse(self.present)
        self.pad.read_pads = lambda: [dict(node="hidraw0", accessible=True), dict(node="hidraw1", accessible=True)]
        with self.assertRaisesRegex(RuntimeError, "Ambiguous"):
            self.pad.wait_pad(True)

    def test_reject_preexisting_pad_or_lost_focus(self):
        self.present = True
        with self.assertRaisesRegex(RuntimeError, "without other"):
            self.pad.prepare()
        self.present = False
        self.screen.focused.return_value = None
        with self.assertRaisesRegex(RuntimeError, "focus"):
            self.pad.prepare()
        self.assertEqual(self.devices, [])

    def test_same_process_and_accessible_device_are_required(self):
        wolf = dict(container="id1", image="image1", pid=42, standard="pal")
        answer = dict(pid=42, standard="pal", pads=[dict(node="hidraw7", accessible=False)])
        with patch.object(client, "command", return_value=json.dumps(answer)) as execute:
            self.pad.read_pads = lambda: client.pad_inventory("rig", wolf)
            with self.assertRaisesRegex(RuntimeError, "inaccessible"):
                self.pad.wait_pad(True)
            self.assertIn("id1", execute.call_args.args)
            execute.return_value = json.dumps(dict(answer, pid=43))
            with self.assertRaisesRegex(RuntimeError, "changed"):
                self.pad.read_pads()

    def test_wolf_inventory_keeps_inaccessible_nodes_distinct_from_absence(self):
        pads = runpy.run_path(str(WOLF / "check-session.py"))["wolf_pads"]
        with (patch.object(Path, "glob", return_value=[Path("/dev/hidraw7")]),
              patch.object(Path, "exists", return_value=True),
              patch.object(Path, "read_text", return_value="HID_NAME=Wolf DualSense (virtual) pad\n"),
              patch("os.access", return_value=False)):
            self.assertEqual(pads(), [dict(node="hidraw7", accessible=False)])

    def test_live_trial_enables_moonlight_controller_removal(self):
        player = Mock(pid=789)
        player.poll.return_value = 0
        with patch.object(client, "containers", return_value=[]), patch.object(
                client.sp, "Popen", return_value=player) as start:
            with client.stream(self.opts, self.spec, self.screen, "isolated", self.root):
                self.assertIn("--multi-controller", start.call_args.args[0])

    def test_scheduled_press_uses_client_pad_and_common_capture_epoch(self):
        self.clock.time = lambda: self.now
        self.pad.attach()
        recorder = Mock(returncode=0)
        recorder.poll.side_effect = lambda: 0 if self.now >= 14 else None
        with (patch.object(client, "time", self.clock), patch.object(client, "recorder_args", return_value=[]),
              patch.object(client.sp, "Popen", return_value=recorder)):
            evidence = client.capture(self.opts, self.spec, self.root, Mock(pid=42, poll=lambda: None),
                                      self.screen, "sink", self.pad.strip, self.pad)
        event, = evidence["events"]
        self.assertAlmostEqual(event["pts_seconds"], 2 + client.schedule(10, 1)[0])
        self.assertIn("submitted_ns", event)
        self.assertEqual(self.actions, [(304, 1), (304, 0)])
        self.screen.click.assert_not_called()
        self.assertEqual(json.loads((self.root / "input.jsonl").read_text()), event)

    def test_trial_orders_steady_capture_before_recovery_and_cleans_up_on_abort(self):
        self.opts.warmup = 0
        self.enterContext(patch.object(client, "Screen", return_value=self.screen))
        self.enterContext(patch.object(client, "display_mode", return_value=(1280, 720, 100)))
        self.enterContext(patch.object(client, "audio_sink", return_value=nullcontext("sink")))
        self.enterContext(patch.object(client, "stream", return_value=nullcontext(Mock(pid=42, poll=lambda: None))))
        self.enterContext(patch.object(client, "check_wolf", return_value=dict(pid=123)))
        self.enterContext(patch.object(client, "routed", return_value=True))
        self.enterContext(patch.object(client, "ready", return_value=(48, 10, 170)))
        self.enterContext(patch.object(client, "pad_inventory", side_effect=lambda *args: self.inventory()))

        def capture(*args):
            self.assertEqual(len(self.devices), 1)
            self.assertTrue(self.present)
            args[-1].click()
            return dict(events=[])

        with patch.object(client, "capture", side_effect=capture):
            trial = client.record(self.opts, self.spec, self.root)
        self.assertEqual(trial["recovery"]["status"], "PASS")
        self.assertFalse(self.present)
        self.screen.click.assert_not_called()
        aborted = self.root / "aborted"
        aborted.mkdir()
        with patch.object(client, "capture", side_effect=KeyboardInterrupt), self.assertRaises(KeyboardInterrupt):
            client.record(self.opts, self.spec, aborted)
        self.assertFalse(self.present)
        self.devices[-1].close.assert_called_once()

    def test_report_uses_fire_band_and_gates_unplug_separately(self):
        def record(options, spec, folder):
            make_clip(folder / "capture.mkv", frames=1390)
            return dict(epoch=10, events=[dict(pts_seconds=0.6)], duration=14, strip=(48, 10, 170),
                        recovery=dict(status="PASS", release_ms=112))

        with patch.object(client, "record", side_effect=record):
            self.assertEqual(live.run(self.opts, [self.spec]), 0)
        with (self.opts.out / "summary.csv").open(newline="") as file:
            row, = csv.DictReader(file)
        self.assertEqual(row["button"], "fire")
        self.assertEqual(float(row["input_p95_ms"]), 60)
        self.assertEqual(row["gamepad_recovery"], "PASS")
        self.assertEqual(float(row["unplug_release_ms"]), 112)
        report = json.loads((self.opts.out / self.spec["label"] / "analysis/report.json").read_text())
        self.opts.max_release_ms = 80
        self.assertEqual(live.assess(report, self.opts)[0], "FAIL")
        report["gamepad"] = dict(status="FAIL", reason="stuck")
        self.assertEqual(live.assess(report, self.opts), ("FAIL", ["stuck"]))
        del report["gamepad"]
        self.assertEqual(live.assess(report, self.opts)[0], "INVALID")
