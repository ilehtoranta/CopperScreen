"""Exercise the actual A/V decoder and compare against known capture-time errors."""
from fractions import Fraction
from pathlib import Path
import struct
import sys
import tempfile
import unittest

import av
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "packaging/wolf/measure"))
import analyze
import probe


def pattern(field, fire=False, mouse=False):
    bits = [(field >> n) & 1 for n in range(8)]
    levels = [1, 0, *bits, sum(bits) % 2, mouse, fire, field % 64 < 5, 0, 1]
    result = np.zeros((180, 96), np.uint8)
    result[10:170] = np.repeat(levels, 10)[:, None] * 255
    return result


def make_clip(path, mouse=False, frames=540):
    # 100 fps capture of a 50 Hz source with one missing field. Video starts
    # at 100 ms and audio at 140 ms. Normalizing the tracks separately fails.
    with av.open(str(path), "w") as mux:
        video = mux.add_stream("ffv1", rate=100)
        video.cctx.width, video.cctx.height, video.cctx.pix_fmt = 96, 180, "gray"
        audio = mux.add_stream("pcm_s16le", rate=48000)
        audio.cctx.layout = "stereo"
        tone = (7000 * np.sin(np.arange(480) * np.pi / 24)).astype(np.int16)
        for i in range(frames):
            field = i // 2
            image = pattern((43 if field == 44 else field) % 256, 56 <= i < 80, mouse and 56 <= i < 80)
            if 50 <= i < 73:
                image[1:8, 1:8] = 255
            frame = av.VideoFrame.from_ndarray(image, format="gray")
            frame.time_base = Fraction(1, 100)
            frame.pts = 10 + i
            mux.mux(video.encode(frame))
            pcm = np.zeros((480, 2), np.int16)
            if field % 64 < 5:
                pcm[:, (field // 64) % 2] = tone
            sound = av.AudioFrame.from_ndarray(pcm.reshape(1, -1), format="s16", layout="stereo")
            sound.sample_rate = 48000
            sound.time_base = Fraction(1, 48000)
            sound.pts = 6720 + i * 480
            mux.mux(audio.encode(sound))
        mux.mux(video.encode())
        mux.mux(audio.encode())


class SignalTests(unittest.TestCase):
    def test_dd_boot_checksum(self):
        image = probe.build()
        self.assertEqual(len(image), 901120)
        self.assertEqual(image[:4], b"DOS\0")
        self.assertEqual(sum(struct.unpack(">256I", image[:1024])) % 0xffffffff, 0)
        self.assertFalse(any(image[1024:]))

    def test_muxed_timeline(self):
        with tempfile.TemporaryDirectory() as work:
            path = Path(work) / "control.mkv"
            make_clip(path)
            frames, tones, gaps = analyze.read_capture(path, (48, 10, 170), (4, 4), 128)
        result = analyze.summarize(frames, tones, gaps, 100, "fire")
        self.assertEqual(result["warnings"], [])
        self.assertEqual(result["pacing"]["unobserved_fields"], 1)
        self.assertEqual(result["pacing"]["repeated_samples"], 271)
        self.assertEqual(result["pacing"]["observed_fields"], 269)
        self.assertEqual(result["pacing"]["field_intervals_ms"]["max"], 40)
        self.assertEqual(result["input"]["latency_ms"]["median"], 60)
        self.assertEqual(result["sync"]["audio_minus_video_ms"]["median"], 40)
        self.assertEqual(result["sync"]["wrong_side"], 0)

    def test_both_standards_and_both_stream_rates(self):
        for fps in (50, 60, 100, 120):
            with self.subTest(fps=fps):
                factor = 2 if fps >= 100 else 1
                frames = [(i/fps, ((252 + i//factor) % 256, False, False), None)
                          for i in range(300 * factor)]
                report = analyze.summarize(frames, [], 0, fps, "mouse")
                self.assertEqual(report["pacing"]["observed_fields"], 300)
                self.assertEqual(report["pacing"]["unobserved_fields"], 0)
                self.assertEqual(report["pacing"]["repeated_samples"], 300 * (factor - 1))
                self.assertIsNone(report["input"]["latency_ms"])
                self.assertIsNone(report["sync"]["audio_minus_video_ms"])

    def test_audio_lead_and_drift(self):
        frames = [(i/50, (i % 256, False, False), None) for i in range(5000)]
        tones = [(i/50 * 1.0001 - 0.1, "LR"[(i // 64) % 2]) for i in range(64, 5000, 64)]
        report = analyze.summarize(frames, tones, 0, 50, "fire")
        self.assertEqual(report["sync"]["drift_ms_per_minute"], 6)
        self.assertLess(report["sync"]["audio_minus_video_ms"]["max"], 0)
        self.assertIsNone(analyze.summarize(frames, tones, 1, 50, "fire")["sync"]["drift_ms_per_minute"])

    def test_corruption_and_ambiguous_press_do_not_invent_results(self):
        image = pattern(51)
        image[110:120] ^= 255
        self.assertIsNone(analyze.read_bands(image, (48, 10, 170)))
        with self.assertRaises(ValueError):
            analyze.summarize([(0, None, False), (0.02, None, False)], [], 0, 50, "fire")
        frames = [(i/50, None if i == 3 else (i, i >= 10, False), None) for i in range(15)]
        report = analyze.summarize(frames, [], 0, 50, "mouse", [0.05, 0.1])
        self.assertEqual(report["pacing"]["unreadable_samples"], 1)
        self.assertEqual(report["pacing"]["unobserved_fields"], 0)
        self.assertTrue(report["input"]["held_at_end"])
        self.assertIsNone(report["input"]["latency_ms"])
        self.assertTrue(report["warnings"])
