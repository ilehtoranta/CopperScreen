"""Live runner controls. No Wolf host, X server, controller or licensed media."""
import csv
import json
import os
from pathlib import Path
import runpy
import shutil
import subprocess
import sys
import tempfile
import time
import tomllib
import unittest
from unittest.mock import Mock, patch

import av
import numpy as np

from test_wolf_measure import make_clip, pattern

WOLF = Path(__file__).resolve().parents[2] / "packaging/wolf"
sys.path.insert(0, str(WOLF / "measure"))
import live
import live_client as client
import probe


class LiveTests(unittest.TestCase):
    def setUp(self):
        work = tempfile.TemporaryDirectory()
        self.addCleanup(work.cleanup)
        self.root = Path(work.name)
        self.args = live.parse(["run", "--host", "wolf", "--context", "rig", "--out", str(self.root / "trial"),
                                "--fps", "100", "--seconds", "10", "--presses", "1", "--repeat", "1"])
        self.spec = next(live.cases([100], ["a4-v1"], 1))
        self.spec.update(width=1280, height=720, display_hz=100, x=624)

    def test_matrix_has_unique_trials_and_readonly_apps(self):
        matrix = list(live.cases([50, 100, 60, 120], ["a4-v1", "a10-v0"], 3))
        self.assertEqual(len(set(s["label"] for s in matrix)), 24)
        self.assertEqual(matrix[7]["app"], matrix[8]["app"])
        fragment = live.apps("/srv/wolf probe", matrix)
        apps = tomllib.loads("[[profiles]]\n" + fragment)["profiles"][0]["apps"]
        self.assertEqual(len({app["runner"]["name"] for app in apps}), 4)
        for app in apps:
            spec = next(s for s in matrix if s["app"] == app["title"])
            runner = app["runner"]
            self.assertEqual(runner["mounts"], ["/srv/wolf probe:/media/probe:ro"])
            self.assertIn(f"COPPERSCREEN_WOLF_AUDIO_FIELDS={spec['audio']}", runner["env"])
            self.assertIn(f"COPPERSCREEN_WOLF_LATEST_FRAME={spec['latest']}", runner["env"])
            self.assertIn("COPPERSCREEN_STANDARD=" + spec["standard"], runner["env"])
            self.assertFalse(json.loads(runner["base_create_json"])["HostConfig"]["Privileged"])
        for path in ("/", "/srv:/rw", "/srv/../", "relative"):
            with self.assertRaises(ValueError):
                live.apps(path, matrix)

    def test_attestation_checks_actual_disk_and_arguments(self):
        check = runpy.run_path(str(WOLF / "check-session.py"))["probe_settings"]
        proc = self.root / "42"
        proc.mkdir()
        disk = self.root / "stream.adf"
        disk.write_bytes(probe.build())
        env = dict(COPPERSCREEN_STANDARD="ntsc", COPPERSCREEN_KICKSTART="/media/probe/rom",
                   COPPERSCREEN_DISK=str(disk), COPPERSCREEN_WOLF_AUDIO_FIELDS="4",
                   COPPERSCREEN_WOLF_LATEST_FRAME="1", GAMESCOPE_WIDTH="1280",
                   GAMESCOPE_HEIGHT="720", GAMESCOPE_REFRESH="120")
        (proc / "environ").write_bytes(b"".join(os.fsencode(f"{k}={v}\0") for k, v in env.items()))
        args = b"/opt/copperscreen/CopperScreen\0--profile\0lightweight-a500-ntsc-kickstart13\0--kickstart\0/media/probe/rom\0"
        (proc / "cmdline").write_bytes(args + os.fsencode(disk) + b"\0")
        self.assertEqual(check(proc), dict(standard="ntsc", fps=120, width=1280, height=720,
                                          audio=4, latest=1, pid=42))
        disk.write_bytes(bytes(901120))
        with self.assertRaisesRegex(ValueError, "disk"):
            check(proc)
        (proc / "cmdline").write_bytes(args + b"/other.adf\0")
        with self.assertRaisesRegex(ValueError, "arguments"):
            check(proc)

    def test_session_must_match_requested_mode_and_be_unique(self):
        actual = dict(self.spec, fps=60)
        with patch.object(client, "command", side_effect=["id", "active stereo\n" + json.dumps(actual)]):
            with self.assertRaisesRegex(RuntimeError, "fps mismatch"):
                client.check_wolf("rig", self.spec)
        with patch.object(client, "command", return_value="id1\nid2"):
            with self.assertRaisesRegex(RuntimeError, "Ambiguous"):
                client.check_wolf("rig", self.spec)
        with patch.object(client, "command", side_effect=["id", json.dumps(self.spec), "image-id"]):
            session = client.check_wolf("rig", self.spec)
            self.assertEqual((session["container"], session["image"]), ("id", "image-id"))

    def test_only_owns_fresh_stream_and_cleans_up_on_error(self):
        screen = Mock()
        with patch.object(client, "containers", return_value=["other"]), patch.object(client.sp, "Popen") as start:
            with self.assertRaisesRegex(RuntimeError, "already running"):
                with client.stream(self.args, self.spec, screen, "isolated", self.root):
                    self.fail("unexpected launch")
            start.assert_not_called()
        player = Mock(pid=789)
        player.poll.side_effect = [None, 0]
        with patch.object(client, "containers", return_value=[]) as listing, patch.object(
                client.sp, "Popen", return_value=player) as start:
            with self.assertRaisesRegex(RuntimeError, "lost focus"):
                with client.stream(self.args, self.spec, screen, "isolated", self.root):
                    raise RuntimeError("lost focus")
            args = start.call_args.args[0]
            self.assertEqual(args[:4], ["moonlight", "stream", "wolf", self.spec["app"]])
            self.assertEqual(args[args.index("--fps") + 1], "100")
            self.assertEqual(start.call_args.kwargs["env"]["PULSE_SINK"], "isolated")
            screen.close_window.assert_called_once_with(789)
            self.assertEqual(listing.call_count, 2)

    def test_monitor_requires_only_the_launched_players_unmuted_stereo(self):
        stream = dict(sink=3, mute=False, corked=False, channel_map="front-left,front-right",
                      properties={"application.process.id": "42"})
        for streams, valid in (([stream], True), ([stream, stream], False), ([dict(stream, mute=True)], False),
                               ([dict(stream, properties={"application.process.id": "99"})], False)):
            replies = [json.dumps([dict(index=3, name="sink", mute=False)]), json.dumps(streams)]
            with patch.object(client, "command", side_effect=replies):
                self.assertEqual(client.routed("sink", 42), valid)

    def test_marker_detection_and_press_schedule(self):
        for field in range(256):
            sample = np.pad(pattern(field)[:, :32], ((44, 37), (0, 0)))
            self.assertEqual(client.locate(sample), (16, 54, 214))
        self.assertIsNone(client.locate(np.zeros((500, 32))))
        presses = client.schedule(45, 30)
        self.assertTrue(all(b - a > 1 for a, b in zip(presses, presses[1:])))
        self.assertGreater(len({round(t % .02, 4) for t in presses}), 3)

    def test_interruption_releases_mouse_and_unloads_sink(self):
        from Xlib import X
        screen = object.__new__(client.Screen)
        screen.dpy = Mock()
        screen.focused = Mock(return_value=Mock())
        window = screen.focused.return_value
        window.query_pointer.return_value = Mock(same_screen=True, win_x=100, win_y=100, mask=0)
        window.get_geometry.return_value = Mock(width=1280, height=720)
        with patch("Xlib.ext.xtest.fake_input") as send, patch.object(client, "command", return_value="72") as execute:
            screen.focused.return_value = None
            with self.assertRaises(RuntimeError):
                screen.click(123)
            send.assert_not_called()
            screen.focused.return_value = window
            with patch.object(client.time, "sleep", side_effect=KeyboardInterrupt), self.assertRaises(KeyboardInterrupt):
                with client.audio_sink():
                    screen.click(123)
            self.assertEqual([c.args[1] for c in send.call_args_list], [X.ButtonPress, X.ButtonRelease])
            execute.assert_called_with("pactl", "unload-module", "72")

    def test_unavailable_session_stops_matrix_and_preserves_results(self):
        with patch.object(client, "record", side_effect=RuntimeError("no client")) as record:
            self.assertEqual(live.run(self.args, list(live.cases([50], ["a4-v1"], 3))), 2)
            record.assert_called_once()
            results = self.args.out / "results.json"
            self.assertEqual(json.loads(results.read_text())["results"][0]["status"], "INVALID")
            with self.assertRaises(FileExistsError):
                live.run(self.args, [self.spec])

    def test_record_command_uses_one_epoch_and_no_frame_rate_conversion(self):
        with patch.dict(os.environ, DISPLAY=":4"):
            command = client.recorder_args("capture.nut", 1800000001, 14, self.spec, "unique")
        self.assertIn(":4+624,0", command)
        self.assertIn("unique.monitor", command)
        self.assertIn("passthrough", command)
        self.assertEqual(command[command.index("-write_index") + 1], "0")
        self.assertEqual(command[command.index("-fragment_size") + 1], "9600")
        self.assertEqual(sum("1800000001/TB" in part for part in command), 2)
        self.assertFalse(any("STARTPTS" in part for part in command))

    @unittest.skipUnless(os.getenv("COPPERSCREEN_WOLF_XVFB") == "1", "requires isolated 640x480 Xvfb and PulseAudio")
    def test_linux_display_input_and_monitor_capture(self):
        from Xlib import X, Xatom
        screen = client.Screen()
        self.addCleanup(screen.dpy.close)
        window = screen.root.create_window(0, 0, 640, 480, 0, X.CopyFromParent,
                                           background_pixel=0, event_mask=X.ButtonPressMask | X.ButtonReleaseMask)
        window.change_property(screen.pid_atom, Xatom.CARDINAL, 32, [os.getpid()])
        window.map()
        window.set_input_focus(X.RevertToParent, X.CurrentTime)
        white = window.create_gc(foreground=0xffffff)
        for i, value in enumerate(pattern(0)[15:170:10, 0]):
            if value:
                window.fill_rectangle(white, 0, 10 + i * 10, 640, 10)
        screen.dpy.sync()
        self.assertEqual(client.locate(screen.sample(304, 480)), (16, 10, 170))
        screen.click(os.getpid())
        events = [screen.dpy.next_event().type for _ in range(screen.dpy.pending_events())]
        self.assertEqual([e for e in events if e in (X.ButtonPress, X.ButtonRelease)], [X.ButtonPress, X.ButtonRelease])
        path = self.root / "devices.nut"
        tone = (7000 * np.sin(np.arange(48000) * np.pi / 24)).astype("<i2")
        raw = self.root / "tone.pcm"
        raw.write_bytes(np.column_stack([tone, np.zeros_like(tone)]).tobytes() * 20)
        with client.audio_sink() as sink:
            spec = dict(x=304, height=480, display_hz=50)
            epoch = int(time.time())
            command = client.recorder_args(path, epoch, 6, spec, sink)
            with raw.open("rb") as source, subprocess.Popen(
                    ["pacat", "--playback", "--raw", "-d", sink, "--rate=48000", "--channels=2",
                     "--format=s16le"], stdin=source) as playback:
                try:
                    result = subprocess.run(command, check=True, timeout=15, stderr=subprocess.PIPE, text=True)
                    self.assertNotRegex(result.stderr, r"(?i)non[- ]?monoton.*DTS|multiple keyframes with same PTS")
                finally:
                    client.stop(playback)
        with av.open(str(path)) as mux:
            audio_pts = [frame.pts for frame in mux.decode(audio=0)]
        self.assertGreater(len(audio_pts), 1)
        self.assertTrue(all(b > a for a, b in zip(audio_pts, audio_pts[1:])))
        frames, tones, _ = live.analyze.read_capture(path, (16, 10, 170), None, 128, require_stereo=True)
        self.assertGreater(len(frames), 100)
        self.assertTrue(all(state == (0, False, False) for _, state, _ in frames))
        self.assertAlmostEqual(frames[-1][0], 6, delta=0.2)
        self.assertTrue(any(0 <= t < 6 and side == "L" for t, side in tones))


    def test_ffmpeg_preserves_submillisecond_capture_times(self):
        ffmpeg = os.environ.get("FFMPEG") or shutil.which("ffmpeg")
        if not ffmpeg:
            self.skipTest("Requires FFmpeg")
        from fractions import Fraction

        epoch = 1800000001
        path = self.root / "burst.nut"
        # X11 can deliver closely spaced frames after a scheduling delay.
        inputs = ["-itsoffset", str(epoch), "-f", "lavfi", "-i",
                  "color=size=32x32:rate=50,trim=end_frame=3,settb=AVTB,setpts=100000+N*200",
                  "-itsoffset", str(epoch), "-f", "lavfi", "-i",
                  "anullsrc=r=48000:cl=stereo:d=0.2"]
        subprocess.run([ffmpeg, "-loglevel", "error", "-copyts", *inputs,
                        *client.ffmpeg_output(path, epoch, 1)], check=True, timeout=15)
        with av.open(str(path)) as mux:
            times = [frame.pts * frame.time_base for frame in mux.decode(video=0)]
        self.assertEqual(times, [Fraction(100000 + i * 200, 1000000) for i in range(3)])

    def test_ffmpeg_common_clock_and_full_report(self):
        ffmpeg = os.environ.get("FFMPEG") or shutil.which("ffmpeg")
        if not ffmpeg:
            self.skipTest("Requires FFmpeg")
        clip = self.root / "control.mkv"
        make_clip(clip, mouse=True, frames=1450)
        epoch = 1800000001

        def record(options, spec, folder):
            # Two independent input tracks with a known nonzero start skew.
            inputs = ["-itsoffset", str(epoch), "-i", str(clip)] * 2
            subprocess.run([ffmpeg, "-loglevel", "error", "-copyts", *inputs,
                            *client.ffmpeg_output(folder / "capture.nut", epoch, 14)],
                           check=True, timeout=30)
            return dict(epoch=epoch, events=[dict(pts_seconds=0.6)], duration=14, strip=(48, 10, 170))

        with patch.object(client, "record", side_effect=record):
            self.assertEqual(live.run(self.args, [self.spec]), 0)
        with (self.args.out / "summary.csv").open(newline="") as file:
            row, = csv.DictReader(file)
        self.assertEqual(float(row["input_p95_ms"]), 60)
        self.assertEqual(float(row["audio_minus_video_ms"]), 40)
        self.assertEqual(float(row["field_p95_ms"]), 20)
        self.assertEqual(int(row["unobserved"]), 1)
        folder = self.args.out / self.spec["label"]
        report = json.loads((folder / "analysis/report.json").read_text())
        self.args.min_transitions = report["pacing"]["transitions_per_second"] + 1
        self.assertEqual(live.assess(report, self.args)[0], "FAIL")
        self.args.min_transitions = None
        self.args.max_field_ms, self.args.max_missing, self.args.max_hold_ms = 19, 0, 39
        self.args.max_input_ms, self.args.max_av_ms = 59, 39
        status, reasons = live.assess(report, self.args)
        self.assertEqual(status, "FAIL")
        self.assertEqual(len(reasons), 5)
        for key, metric in (("sync", "audio_minus_video_ms"), ("input", "latency_ms"), ("pacing", "field_intervals_ms")):
            with patch.dict(report[key], {metric: None}):
                self.assertEqual(live.assess(report, self.args)[0], "INVALID")
        with self.assertRaisesRegex(ValueError, "timeline"):
            live.evaluate(self.args, folder, self.spec, dict(strip=(48, 10, 170), duration=14,
                                                         events=[dict(pts_seconds=epoch + 0.6)]))
        self.args.seconds, self.args.max_drift = 70, 5
        report["capture"]["seconds"] = 70
        self.assertEqual(live.assess(report, self.args)[0], "INVALID")
        report["sync"]["drift_ms_per_minute"] = -6
        self.assertEqual(len(live.assess(report, self.args)[1]), 6)
