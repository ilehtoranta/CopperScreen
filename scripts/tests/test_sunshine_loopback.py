"""Headless controls. No installed Sunshine, network, user inputs or recordings."""
import ctypes as c
import json
from fractions import Fraction
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import Mock, patch
from xml.etree import ElementTree as ET

if sys.platform != "win32":
    raise unittest.SkipTest("Windows only")

import av
import numpy as np
from test_wolf_measure import pattern

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "packaging/wolf/measure"))
import loopback as lb
import moonlight_core as core


class LoopbackTests(unittest.TestCase):
    def setUp(self):
        self.root = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.lib = Mock()
        self.lib.LiGetLaunchUrlQueryParameters.return_value = b"&corever=1"
        self.spec = dict(width=96, height=180, x=32, fps=50, app="Probe")
        self.r = lb.Receiver(self.lib, self.spec)

    def test_phase25_uses_same_transport_and_reverses_controls(self):
        args = ["run", "--fps", "50", "--prediction", "parallel", "--pal-transport", "60",
                "--policy", "a2-v3", "a2-v4", "--repeat", "2", "--status", "status.json",
                "--identity", "identity", "--out", "trial", "--dll", "moonlight.dll"]
        with self.assertRaises(SystemExit):
            lb.live.parse(args, windows=True, loopback=True)
        cases = lb.matrix_for(lb.live.parse(args + ["--pal-burst"], windows=True, loopback=True))
        self.assertEqual([x["latest"] for x in cases], [3, 4, 4, 3])
        self.assertTrue(all(x["pal_burst"] and x["fps"] == 60 and x["audio"] == 2 for x in cases))
        self.assertEqual(cases[1]["app"], "CopperScreen Probe PAL a2-v4 parallel")

    def test_phase25_requires_active_guard_and_progress_through_worker_check(self):
        def state(n):
            return dict(prediction=dict(guarded=True, publishedFrames=n, presentedFrames=n-1,
                                        protectedFields=0, inputRefills=2))
        a, b, c = state(10), state(20), state(25)
        self.assertEqual(lb.guard_metrics(a, b, c)["publishedFrames"], 15)
        with self.assertRaises(RuntimeError):
            lb.guard_metrics(a, b, a)
        b["prediction"]["guarded"] = False
        with self.assertRaises(RuntimeError):
            lb.guard_metrics(a, b, c)

    def test_pal_refill_keeps_queued_transport_control(self):
        opts = lb.live.parse(["run", "--fps", "50", "--prediction", "parallel", "--pal-transport", "60",
                              "--policy", "a2-v0", "a2-v3", "--repeat", "2", "--status", "status.json",
                              "--identity", "identity", "--out", "trial", "--dll", "moonlight.dll"],
                             windows=True, loopback=True)
        cases = lb.matrix_for(opts)
        self.assertEqual([x["latest"] for x in cases], [0, 3, 3, 0])
        self.assertTrue(all(x["standard"] == "pal" and x["fps"] == 60 for x in cases))
        self.assertEqual(cases[1]["app"], "CopperScreen Probe PAL a2-v3 parallel")

    def test_pal_comparison_keeps_guest_pal_and_reverses_arms(self):
        opts = lb.live.parse(["run", "--fps", "50", "--prediction", "parallel", "--pal-comparison",
                              "--repeat", "2", "--status", "status.json", "--identity", "identity",
                              "--out", "trial", "--dll", "moonlight.dll"], windows=True, loopback=True)
        cases = lb.matrix_for(opts)
        arms = [(50, 0), (60, 0), (60, 1)]
        self.assertEqual([(x["fps"], x["latest"]) for x in cases], arms + arms[::-1])
        self.assertTrue(all(x["standard"] == "pal" and x["audio"] == 2 for x in cases))
        self.assertEqual(len(set(x["label"] for x in cases)), 6)
        self.assertEqual(cases[2]["app"], "CopperScreen Probe PAL a2-v1 parallel")

    def test_prediction_pairs_reverse_and_keep_policy(self):
        opts = type("Options", (), dict(fps=[60], policy=["a2-v2"], repeat=2,
                                      input="mouse", prediction="both", pal_transport=None))
        cases = lb.matrix_for(opts)
        self.assertEqual([x["prediction"] for x in cases], ["ordinary", "parallel", "parallel", "ordinary"])
        self.assertEqual(len(set(x["label"] for x in cases)), 4)
        self.assertEqual(cases[1]["app"], "CopperScreen Probe NTSC a2-v2 parallel")

    def test_prediction_comparison_uses_control_even_when_reversed(self):
        path = self.root / "summary.csv"
        data = ("prediction,label,processors,display_hz,stream_fps,presses,status,input_median_ms,"
                "input_p95_ms,decoder_input_median_ms,changes_per_second,field_p95_ms,longest_hold_ms,unobserved\n"
                "parallel,x-parallel,abc,60,60,5,PASS,61,83,56,59,17,34,8\n"
                "ordinary,x-ordinary,abc,60,60,5,PASS,71,82,60,60,17,34,1\n")
        path.write_text(data)
        lb.compare_predictions(self.root)
        result, = json.loads((self.root / "comparisons.json").read_text())
        self.assertEqual(result["parallel_minus_ordinary"]["input_median_ms"], -10)
        self.assertEqual(result["parallel_minus_ordinary"]["unobserved"], 7)
        path.write_text(data.replace("abc", "def", 1))
        with self.assertRaises(ValueError):
            lb.compare_predictions(self.root)

    def test_prediction_requires_verified_progress(self):
        def state(i):
            return dict(pid=1, prediction=dict(pid=1, cpus=[2, 4, 6], fields=i*100, hits=i*50,
                edges=i*2, alternate=i, mode="parallel", error=None,
                workers=[dict(Cpu=c, Confirmed=i*100, Built=i*10, Matched=i) for c in (4, 6)]))
        self.assertEqual(lb.prediction_delta("parallel", state(1), state(2))["hits"], 50)
        def staggered(i):
            sample = state(i)
            report = sample["prediction"]
            report["cpus"].append(8)
            report["workers"].append(dict(Cpu=8, Confirmed=i*100, Built=i*8, Matched=i))
            return sample
        start, end = staggered(1), staggered(2)
        start["prediction"]["earlyPresses"] = 0
        end["prediction"]["earlyPresses"] = 1
        start["prediction"]["missingSamples"] = 100
        end["prediction"]["missingSamples"] = 102
        stats = lb.prediction_delta("parallel", start, end)
        self.assertEqual(stats["missing_samples"], 2)
        self.assertEqual(stats["early_presses"], 1)
        self.assertEqual(stats["toggle_matches"], 2)
        self.assertEqual(stats["transition_ready_pct"], 50)
        wrong = staggered(2)
        wrong["prediction"]["alternate"] = 4
        with self.assertRaises(RuntimeError):
            lb.prediction_delta("parallel", staggered(1), wrong)
        with self.assertRaises(RuntimeError):
            lb.prediction_delta("parallel", state(1), staggered(2))
        for change in (dict(pid=3), dict(error="mismatch"), dict(mode="ordinary"), dict(hits=50),
                       dict(workers=[]), dict(workers=state(1)["prediction"]["workers"])):
            end = state(2)
            end["prediction"].update(change)
            with self.assertRaises(RuntimeError):
                lb.prediction_delta("parallel", state(1), end)

    def test_annex_b_and_opus_callbacks(self):
        encoder = av.CodecContext.create("libx264", "w")
        encoder.width, encoder.height = 96, 180
        encoder.pix_fmt = "yuv420p"
        encoder.time_base = Fraction(1, 50)
        encoder.options = {"tune": "zerolatency", "preset": "ultrafast"}
        packet, = encoder.encode(av.VideoFrame.from_ndarray(pattern(34), format="gray"))
        raw = c.create_string_buffer(bytes(packet))
        tail = core.Entry(None, c.addressof(raw)+4, packet.size-4, 0)
        head = core.Entry(c.pointer(tail), c.addressof(raw), 4, 1)
        unit = core.Unit(head=c.pointer(head), length=packet.size)
        self.assertEqual(self.r.video(c.pointer(unit)), 0, self.r.error)
        pixels = self.r.sample(32, 180)
        self.assertEqual(lb.client.analyze.read_bands(pixels, lb.client.locate(pixels)), (34, False, False))
        with self.r.track():
            self.r.audio(b"\xf8\xff\xfe", 3)
            self.r.poll()
            (_, pcm), = self.r.drain()
            self.assertEqual(len(pcm), 960*8)
            self.assertEqual(np.abs(np.frombuffer(pcm, np.float32)).max(), 0)
            self.r.pending.append((self.r.clock.anchor + 100_000_000, pcm))
            with self.assertRaises(RuntimeError):
                list(self.r.drain())

    def test_pal_burst_is_opt_in_and_bounds_age_without_reusing_frames(self):
        args = ["run", "--fps", "50", "--prediction", "parallel", "--pal-transport", "60",
                "--policy", "a2-v3", "--repeat", "1", "--status", "status.json",
                "--identity", "identity", "--out", "trial", "--dll", "moonlight.dll"]
        def spec(extra):
            return lb.matrix_for(lb.live.parse(args + extra, windows=True, loopback=True))[0]
        self.assertNotIn("pal_burst", spec([]))
        r = self.r
        r.spec = spec(["--pal-burst"])
        self.assertTrue(r.spec["pal_burst"])
        self.assertEqual(r.spec["app"], spec([])["app"])
        r.spec["display_hz"] = 60
        r.reset_pacing(0, None, "mouse")
        self.assertTrue(r.paced)
        r.picture = ((2, 19_000_000, "b"), (1, 0, "a"))
        with patch.object(lb.client.analyze, "read_bands", return_value=(9, False, False)), \
                patch.object(lb, "qpc", side_effect=[20_000_000, 36_000_000, 53_000_000]):
            self.assertEqual(r.sample(32, 180), "a")
            self.assertEqual(r.sample(32, 180), "b")
            r.picture = ((4, 51_000_000, "d"), (3, 32_999_999, "c"))
            self.assertEqual(r.sample(32, 180), "d")
        self.assertEqual(r.latest_markers, [(0, (9, False, False))])

    def test_pal_synthetic_bursts_preserve_all_fields_across_wrap(self):
        # Five fields per six ticks. Delay the first arrival into the second
        # tick, then allow the queue to drain on the sixth. No marker feedback.
        r = self.r
        r.paced, r.max_age_ns = True, 20_000_000
        r.shown = r.last_latest = r.latest_skipped = 0
        r.deferred = r.skipped = r.extra_ns = r.ticks = 0
        newest = (0, 0, 0)
        shown, latest = [], []
        with patch.object(lb, "qpc") as now:
            for tick in range(74 * 6):
                stamp = round((tick+1) * 1e9 / 60)
                now.return_value = stamp
                for _ in range((0, 2, 1, 1, 1, 0)[tick % 6]):
                    prev = newest
                    newest = (prev[0]+1, stamp-1_000_000, (prev[0]+1) % 256)
                    r.picture = (newest, prev)
                if tick == 0:
                    r.picture = (newest, None)
                shown.append(r.sample(32, 180))
                latest.append(newest[2])
        def missing(values):
            return sum(max(0, (b-a) % 256 - 1) for a, b in zip(values, values[1:]))
        self.assertEqual((missing(latest), missing(shown)), (74, 0))
        self.assertEqual((r.latest_skipped, r.skipped), (74, 0))

    def test_ntsc_burst_plays_in_order_then_expires_old_picture(self):
        r = self.r
        r.paced = True
        r.shown = r.last_latest = r.latest_skipped = 0
        r.deferred = r.skipped = r.extra_ns = r.ticks = 0
        r.picture = ((2, 19_000_000, "b"), (1, 2_000_000, "a"))
        with patch.object(lb, "qpc", side_effect=[20_000_000, 36_000_000, 53_000_000]):
            self.assertEqual(r.sample(32, 180), "a")
            self.assertEqual(r.sample(32, 180), "b")
            r.picture = ((4, 51_000_000, "d"), (3, 27_000_000, "c"))
            self.assertEqual(r.sample(32, 180), "d")
        self.assertEqual((r.skipped, r.latest_skipped, r.deferred), (1, 2, 1))
        self.assertEqual(r.extra_ns, 17_000_000)

    def test_decoder_scheduling_restores_priority_on_invalid_capture(self):
        import windows_io
        process = c.c_void_p(-1)
        original = windows_io.kernel.GetPriorityClass(process)
        with self.assertRaisesRegex(RuntimeError, "interrupted"):
            with lb.decoder_scheduling() as active:
                self.assertEqual(active, windows_io.kernel.GetPriorityClass(process))
                raise RuntimeError("interrupted")
        self.assertEqual(original, windows_io.kernel.GetPriorityClass(process))

    def test_minute_windows_preserve_wrap_and_cross_boundary_input(self):
        frames = [(t, (n, False, False), None) for t, n in
                  [(59.98, 255), (60, 1), (60.02, 1), (60.04, 2)]]
        first, second = lb.live.minute_windows(frames, [(59.98, 60.04)])
        self.assertEqual(first["input_ms"]["median"], 60)
        self.assertIsNone(second["input_ms"])
        self.assertEqual((second["unobserved_fields"], second["repeated_samples"]), (1, 1))

    def test_decoder_response_keeps_missing_and_excludes_stale_presses(self):
        pressed = pattern(34, mouse=True)
        events = [dict(down_ns=10, up_ns=100000010)] * 2
        frames = [(1, 9, pressed), (2, 15, pattern(33)), (3, 50000010, pressed)]
        result = lb.decoder_latency(events, [frames, []], lb.client.locate(pressed))
        self.assertEqual(result, dict(per_press_ms=[50, None], count=1, median_ms=50))
        with self.assertRaisesRegex(RuntimeError, "trace count"):
            lb.decoder_latency(events, [], None)

    def test_busy_or_changed_application_is_never_cancelled(self):
        local = object.__new__(core.Local)
        local.get = Mock(return_value=ET.fromstring("<root><PairStatus>1</PairStatus><currentgame>7</currentgame></root>"))
        with self.assertRaises(RuntimeError):
            local.launch(self.lib, self.spec, 20000)
        with self.assertRaises(RuntimeError):
            local.cancel("9")
        self.assertEqual([x.args[0] for x in local.get.call_args_list], ["serverinfo", "serverinfo"])

    def test_warm_anchor_ignores_first_packet_jitter_but_checks_first_stall(self):
        for delay in (18_000_000, 31_000_000):
            receiver = lb.Receiver(self.lib, self.spec)
            times = [i * 20_000_000 for i in range(20)] + [400_000_000 + delay]
            with patch.object(lb, "qpc", side_effect=times):
                for _ in range(20):
                    receiver.audio(b"\xf8\xff\xfe", 3)
                with receiver.track():
                    receiver.audio(b"\xf8\xff\xfe", 3)
                    receiver.poll()
                    if delay > 30_000_000:
                        with self.assertRaisesRegex(RuntimeError, "clock error"):
                            list(receiver.drain())
                    else:
                        (stamp, pcm), = receiver.drain()
                        self.assertEqual(stamp, 400_000_000)
                        self.assertEqual(len(pcm), 960 * 8)
                        self.assertEqual(receiver.clock.raw_peak, delay)

    def test_audio_clock_tracks_slow_skew_but_rejects_a_stall(self):
        for direction in (1, -1):
            clock = lb.PlayoutClock()
            last = None
            for i in range(36000):
                # 100 ppm drifts by 36 ms in six minutes. Include isolated jitter.
                actual = i * (10_000_000 + direction * 1000)
                stamp = clock.packet(actual + (7_000_000 if i % 101 == 80 else 0), 480)
                if last is not None:
                    self.assertLessEqual(abs(stamp - last - 10_000_000), 2500)
                last = stamp
            self.assertAlmostEqual(clock.report()["raw_drift_ms_per_minute"], direction * 6, places=2)
            self.assertLess(abs(actual - stamp), 1_000_000)
            with self.assertRaisesRegex(RuntimeError, "clock error"):
                clock.packet(actual + 55_000_000, 480)

    def test_capture_worker_preserves_order_and_surfaces_failure(self):
        writer = Mock()
        with lb.win.encoder(writer, True) as submit:
            for t in (12, 31, 47):
                submit(t, b"strip", [(t + 1, b"pcm")])
        self.assertEqual([call.args[0] for call in writer.method_calls], [12, 13, 31, 32, 47, 48])
        writer.sound.side_effect = OSError("disk full")
        with self.assertRaisesRegex(OSError, "disk full"), lb.win.encoder(writer, True) as submit:
            submit(1, b"strip", [(2, b"pcm")])

    def test_loopback_only_and_cleanup_on_failed_start(self):
        local = object.__new__(core.Local)
        local.get = Mock(side_effect=[ET.fromstring(xml) for xml in (
            "<root><PairStatus>1</PairStatus><currentgame>0</currentgame><appversion>7.1.1.-1</appversion></root>",
            "<root><App><ID>8</ID><AppTitle>Probe</AppTitle></App></root>",
            "<root><sessionUrl0>rtsp://192.0.2.1:48010</sessionUrl0></root>")])
        app, server, cfg, url = local.launch(self.lib, self.spec, 20000)
        self.assertEqual(server.address, b"127.0.0.1")
        self.assertEqual(cfg.audio, 0x302ca)
        self.assertEqual(bytes(cfg.key).hex(), local.get.call_args.kwargs["rikey"])
        with self.assertRaises(RuntimeError):
            core.start(self.lib, server, cfg, url, self.r)
        self.lib.LiStartConnection.assert_not_called()
        opts = lb.live.parse(["run", "--identity", "private", "--dll", "core.dll", "--input", "gamepad",
                              "--status", str(self.root / "host.json"), "--out", str(self.root / "out")],
                             windows=True, loopback=True)
        local.launch = Mock(return_value=(app, server, cfg, url))
        local.cancel = Mock()
        with (patch.object(core, "Local", return_value=local), patch.object(core, "load", return_value=self.lib),
              patch.object(lb, "display", return_value=(96, 180, 60)), self.assertRaises(RuntimeError)):
            lb.record(opts, self.spec, self.root)
        local.cancel.assert_called_once_with("8")

    def test_transport_changes_only_stream_rate(self):
        opts = lb.live.parse(["run", "--identity", "private", "--dll", "core.dll",
                              "--status", "host.json", "--out", "out", "--fps", "50", "60",
                              "--policy", "a4-v0", "--repeat", "1", "--pal-transport", "60"],
                             windows=True, loopback=True)
        pal, ntsc = lb.matrix_for(opts)
        self.assertEqual((pal["app"], pal["standard"], pal["fps"]),
                         ("CopperScreen Probe PAL a4-v0", "pal", 60))
        self.assertEqual((ntsc["standard"], ntsc["fps"]), ("ntsc", 60))
        self.assertNotEqual(pal["label"], ntsc["label"])

    def test_interrupted_trial_is_archived_before_full_restart(self):
        attempts = []
        def capture():
            path = self.root / "capture.mkv"
            self.assertFalse(path.exists())
            attempts.append(1)
            path.write_bytes(bytes(attempts))
            if len(attempts) == 1:
                (self.root / "input.jsonl").write_text("interrupted")
                raise lb.win.FocusLost("lost")
            return {"events": [2]}
        recover = Mock()
        evidence = lb.guarded_capture(self.root, 1, capture, recover)
        recover.assert_called_once()
        self.assertEqual(evidence["events"], [2])
        self.assertEqual(evidence["focus_interruptions"][0]["status"], "INVALID")
        self.assertEqual((self.root / "interrupted-1/input.jsonl").read_text(), "interrupted")
        self.assertEqual((self.root / "interrupted-1/capture.mkv").read_bytes(), bytes([1]))
        self.assertEqual((self.root / "capture.mkv").read_bytes(), bytes([1, 1]))

    def test_focus_retries_bounded_and_no_retry_on_other_errors(self):
        recover = Mock()
        with self.assertRaisesRegex(RuntimeError, "encoder"):
            lb.guarded_capture(self.root, 2, Mock(side_effect=RuntimeError("encoder")), recover)
        recover.assert_not_called()
        attempt = Mock(side_effect=lb.win.FocusLost("lost"))
        with self.assertRaises(lb.win.FocusLost):
            lb.guarded_capture(self.root, 1, attempt, recover)
        self.assertEqual(attempt.call_count, 2)
        recover.assert_called_once()

    def test_no_dispatch_to_different_window_of_same_process(self):
        self.r.window = 88
        with patch.object(lb, "foreground", return_value=99), self.assertRaises(lb.win.FocusLost):
            self.r.mouse(7, True)
        self.lib.LiSendMouseButtonEvent.assert_not_called()

    def test_display_request_restored_on_abort(self):
        import windows_io
        kernel = Mock()
        kernel.SetThreadExecutionState.return_value = 0x80000001
        with patch.object(windows_io, "kernel", kernel), self.assertRaises(KeyboardInterrupt):
            with windows_io.awake():
                raise KeyboardInterrupt
        self.assertEqual([x.args[0].value for x in kernel.SetThreadExecutionState.call_args_list],
                         [0x80000003, 0x80000001])

    def test_held_disconnect_uses_protocol_mask(self):
        self.lib.LiSendControllerArrivalEvent.return_value = 0
        self.lib.LiSendMultiControllerEvent.return_value = 0
        pad = lb.RemotePad(self.lib)
        pad.update(4096)
        pad.close()
        self.assertEqual([call.args[:3] for call in self.lib.LiSendMultiControllerEvent.call_args_list],
                         [(0, 1, 4096), (0, 0, 0)])

    @unittest.skipUnless(os.getenv("COPPERSCREEN_MOONLIGHT_DLL"), "requires built Moonlight core")
    def test_native_pairing_rejects_bad_response(self):
        lib = core.load(Path(os.environ["COPPERSCREEN_MOONLIGHT_DLL"]))
        self.assertEqual(lib.LiGetLaunchUrlQueryParameters(), b"&corever=1")
        with (patch.object(core, "exchange", return_value=b'<root status_code="400"/>') as exchange,
              patch("builtins.print"), self.assertRaisesRegex(RuntimeError, "Pairing failed")):
            core.pair(lib, self.root / "pair")
        self.assertTrue(exchange.call_args.args[1].startswith("/serverinfo?"))
        self.assertFalse((self.root / "pair/server.pem").exists())
