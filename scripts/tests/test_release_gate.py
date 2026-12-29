import json
from pathlib import Path
import subprocess
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch
from zipfile import ZipFile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import release_gate as gate


class ReleaseGateTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.path = self.root / "report"
        self.row = dict(Model="Amiga1200", Dma="AgaAlice", Display="AgaLisa", Timing="Pal",
                        Cpu="AccurateM68020", Adaptive=False, ChipKiB=2048, SlowKiB=0,
                        FastKiB=4096, Product="Full", Sha256="ROM", HdfSha256="HDF",
                        Takeover=True, Fields=100, Error=None, Exec={"Status": 0},
                        Port=1, Screen=2, Window=3)
        self.plan = {gate.key(self.row)}

    def report(self, rows, sweep="desktop"):
        self.path.write_text("".join(json.dumps(r) + "\n" for r in rows))
        gate.check_report(self.path, sweep, self.plan, "Full", "ROM", "HDF")

    def test_sweeps(self):
        for sweep in ("matrix", "exec", "desktop"):
            self.report([self.row], sweep)
        for sweep, changes in [
            ("desktop", dict(Error="Desktop timeout")), ("desktop", dict(Window=0)),
            ("desktop", dict(HdfSha256="other")), ("matrix", dict(Takeover=False)),
            ("matrix", dict(Sha256="old")), ("exec", dict(Exec={"Status": 1})),
            ("exec", dict(Fields=301)), ("exec", dict(Skipped=True)),
            ("matrix", dict(TimedOut=True)), ("matrix", dict(FastKiB=8192)),
        ]:
            with self.subTest(changes=changes), self.assertRaises(ValueError):
                self.report([self.row | changes], sweep)

    def test_exact_coverage(self):
        rows = [self.row | {"FastKiB": n} for n in range(1448)]
        self.assertEqual(len(gate.expected(rows)), 1448)
        with self.assertRaises(ValueError):
            gate.expected(rows[:-1] + rows[:1])
        for bad in ([], [self.row, self.row], [dict(self.row, Adaptive=True)]):
            with self.assertRaises(ValueError):
                self.report(bad)

    def test_skip_even_with_zero_exit(self):
        for outcome in ("NotExecuted", "Failed", "Passed"):
            self.path.write_text(f'<TestRun xmlns="urn:trx"><Results><UnitTestResult '
                                 f'testName="Class.Method" outcome="{outcome}"/></Results></TestRun>')
            if outcome == "Passed":
                gate.check_trx(self.path, "Method")
            else:
                with self.assertRaises(ValueError):
                    gate.check_trx(self.path, "Method")
        self.path.write_text("<TestRun/>")
        with self.assertRaises(ValueError):
            gate.check_trx(self.path, "Method")

    def test_packaged_products_require_all_sweeps(self):
        tests = self.root / "build/tests.dll"
        tests.parent.mkdir()
        tests.touch()
        firmware = self.root / "CopperScreen/Firmware"
        firmware.mkdir(parents=True)
        for product in ("Full", "Mini"):
            archive = self.root / (product + ".zip")
            with ZipFile(archive, "w") as package:
                for name in ("CopperScreen.dll", "CopperMod.Amiga.Lightweight.dll", "Copper68k.dll"):
                    (tests.parent / name).write_bytes(b"build")
                    package.writestr(name, b"candidate")
                for sample in gate.SAMPLES:
                    package.write(gate.ROOT / "CopperScreen/Samples" / sample, "Samples/" + sample)
                if product == "Mini":
                    package.writestr("ROM/CopperStart-Mini.rom", b"ROM")

            calls = []

            def simulate(test, sweep, evidence, env, timeout):
                calls.append(sweep)
                self.assertEqual((test.parent / "CopperScreen.dll").read_bytes(), b"candidate")
                self.assertNotIn("COPPERSCREEN_DESKTOP_PRIOR", env)
                self.assertNotIn("COPPERSCREEN_DESKTOP_A1200_4M", env)
                inputs = Path(env["COPPERSCREEN_COPPERSTART_PAIR"])
                if sweep == "plan":
                    if product == "Full":
                        (inputs / "CopperStart-Full.rom").write_bytes(b"ROM")
                        (inputs / "CopperOS.hdf").write_bytes(b"disk")
                    gate.save(Path(env["COPPERSCREEN_RELEASE_PLAN"]), [self.row])
                    return
                report = Path(env["COPPERSCREEN_" + sweep.upper() + "_REPORT"])
                report.write_text(json.dumps(self.row | {"Product": product}))

            (firmware / "CopperStartMini.sha256").write_text("ROM")
            gate.save(firmware / "CopperStartA1200.json", {"sha256": "ROM"})
            gate.save(firmware / "CopperOsA1200.json", {"Sha256": "HDF"})
            args = SimpleNamespace(itch_channel=None, github=False, workers=1, timeout=1, version="1.4.1")
            def fixture_digest(path, real=gate.digest):
                if path.suffix == ".copperplay":
                    return real(path)
                return "HDF" if path.suffix == ".hdf" else "ROM"

            with patch.object(gate, "ROOT", self.root), patch.object(gate, "COUNT", 1), \
                 patch.object(gate, "run_test", simulate), \
                 patch.object(gate, "digest", fixture_digest), \
                 patch.dict(gate.os.environ, COPPERSCREEN_DESKTOP_PRIOR="old", COPPERSCREEN_DESKTOP_A1200_4M="1"):
                gate.qualify(archive, tests, self.root / product, self.root / (product + "-reports"), args)
            self.assertEqual(calls, ["plan", "matrix", "exec"] + (["desktop"] if product == "Full" else []))

    def publish(self, github, action):
        files = [self.root / name for name in (["one.zip", "two.zip"] if github else ["one.zip"])]
        for file in files:
            file.write_bytes(b"package")
        args = SimpleNamespace(archives=files, version="1.4.1", timeout=1,
                               github=github, itch_channel=None if github else "windows-x64")
        with patch.object(gate, "qualify", side_effect=action), \
             patch.object(subprocess, "check_output", return_value="commit"), \
             patch.object(subprocess, "run") as run:
            self.commands = run
            gate.gate(args, self.root, self.root)

    def test_missing_bundled_sample_is_rejected(self):
        with self.assertRaisesRegex(ValueError, "Missing or changed sample"):
            gate.check_samples(self.root)

    def test_github_includes_verified_standalone_samples(self):
        self.publish(True, [None, None])
        command = self.commands.call_args.args[0]
        self.assertEqual(command[:3], ["gh", "release", "create"])
        assets = [Path(p) for p in command if p.endswith(".copperplay")]
        self.assertEqual({p.name: gate.digest(p) for p in assets}, gate.SAMPLES)

    def test_changed_sample_blocks_github(self):
        def change(*_):
            (self.root / "samples/Lotus-2.copperplay").write_bytes(b"changed")
        with self.assertRaisesRegex(ValueError, "changed sample"):
            self.publish(True, change)
        self.assertEqual(self.commands.call_count, 1)

    def test_failure_on_last_asset_blocks_github(self):
        with self.assertRaises(ValueError):
            self.publish(True, [None, ValueError("failed")])
        self.assertEqual(self.commands.call_count, 1)  # build only

    def test_hung_test_blocks_butler(self):
        with self.assertRaises(subprocess.TimeoutExpired):
            self.publish(False, subprocess.TimeoutExpired("vstest", 1))
        self.assertEqual(self.commands.call_count, 1)

    def test_package_change_blocks_butler(self):
        with self.assertRaises(ValueError):
            self.publish(False, lambda archive, *_: archive.write_bytes(b"changed"))
        self.assertEqual(self.commands.call_count, 1)

    def test_success_calls_publisher_once(self):
        self.publish(False, [None])
        self.assertEqual(self.commands.call_count, 2)
        self.assertEqual(self.commands.call_args.args[0][:2], ["butler", "push"])


if __name__ == "__main__":
    unittest.main()
