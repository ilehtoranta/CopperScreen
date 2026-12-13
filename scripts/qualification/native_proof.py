"""Run bounded, deterministic CopperScreen replays outside the source tree (Python 3.11+)."""
import hashlib
import json
from pathlib import Path
import subprocess


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(path):
    with path.open("rb") as source:
        return hashlib.file_digest(source, "sha256").hexdigest()


class Replay:
    def __init__(self, path):
        self.path = path
        self.lines = path.read_text(encoding="utf-8-sig").splitlines()
        self.signals = [line for line in self.lines if line.startswith("SIGNAL ")]
        self.engine = next((line for line in self.lines if line.startswith("engine=")), "")
        require("unsupported=none" in self.engine, f"Unexpected runner status. See {path}")
        self.result = dict(pair.split("=", 1) for pair in self.engine.split() if "=" in pair)

    def series(self):
        for line in self.signals:
            fields = line.split()
            yield tuple(map(int, fields[1:10]))

    def identical(self, other):
        require(self.signals and self.signals == other.signals,
                f"Per-field picture or audio mismatch between {self.path} and {other.path}")
        for key in ["completed", "cycle", "cpu", "hardware", "output"]:
            require(self.result[key] == other.result[key], f"{key} mismatch in {other.path}")


class NativeProof:
    def __init__(self, runner, directory):
        self.runner = Path(runner).resolve(strict=True)
        self.directory = Path(directory).resolve()
        self.directory.mkdir(parents=True, exist_ok=False)

    def script(self, name, events):
        path = self.directory / f"{name}.json"
        with path.open("x", encoding="utf-8") as target:
            json.dump(events, target, indent=2)
        return path

    def run(self, name, args, fields, extra=()):
        log = self.directory / f"{name}.log"
        command = ["dotnet", self.runner, *args, "--frames", str(fields), *extra]
        print(f"Running {name} for {fields} fields", flush=True)
        with log.open("xb") as target:
            status = subprocess.run(command, cwd=self.directory, stdout=target,
                                    stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL, check=False)
        require(status.returncode == 0, f"Runner failed with exit {status.returncode}. See {log}")
        replay = Replay(log)
        require(int(replay.result["frames"]) == fields, f"Short run in {log}")
        return replay

    def resume(self, name, args, split, continuation):
        # Warm-up advances the same absolute input script without collecting hashes.
        prefix = self.directory / f"{name}-initial.cps"
        before = self.directory / f"{name}-continuous.cps"
        after = self.directory / f"{name}-resumed.cps"
        common = [*args, "--signal-probe"]
        a = self.run(name + "-continuous", common, continuation,
                     ["--warmup", str(split), "--save-state", before])
        self.run(name + "-save", args, split, ["--save-state", prefix])
        b = self.run(name + "-resumed", common, continuation,
                     ["--load-state", prefix, "--save-state", after])
        require(len(a.signals) == continuation, f"Missing checks in {a.path}")
        a.identical(b)
        state = digest(before)
        require(state == digest(after), f"Final state differs for {name}")
        print(f"{name} matched {continuation} fields after {split}, final SHA-256 {state}")
        return state
