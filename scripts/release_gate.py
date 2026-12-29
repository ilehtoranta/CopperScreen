"""Qualify actual CopperScreen archives before handing them to a publisher."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import uuid
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
COUNT = 1448
# Only these reviewed input-only v2 recordings may accompany a release.
SAMPLES = {
    "Rainbow-Islands.copperplay": "4DB6D32D0A3B23832B9A8392462F4C880886D3DEF33C45095C74AA45E3AE7608",
    "Lotus-2.copperplay": "9A0F2459C4D40D238426692B6B4D3644A1CAB9C1CDD72DEDEBE9BB00B41B8B4D",
}
KEY = "Model Dma Display Timing Cpu Adaptive ChipKiB SlowKiB FastKiB".split()
TESTS = {
    "plan": "WriteReleasePlan",
    "matrix": "BootAndCheckFittedRam",
    "exec": "ExecDetectsAndAllocatesFittedRam",
    "desktop": "FullBootsCopperOsDesktopAcrossConfigurations",
}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest().upper()


def key(row):
    values = tuple(row[name] for name in KEY)
    require(all(type(v) is str and v for v in values[:5]) and type(values[5]) is bool
            and all(type(v) is int and v >= 0 for v in values[6:]), f"Invalid key {values}")
    return values


def expected(plan):
    keys = {key(row) for row in plan}
    require(len(keys) == len(plan) == COUNT, f"Expected {COUNT} distinct configurations")
    return keys


def check_trx(path, method):
    results = ET.parse(path).findall(".//{*}UnitTestResult")
    require(len(results) == 1 and results[0].get("outcome") == "Passed"
            and results[0].get("testName", "").split(".")[-1] == method,
            f"{method} missing, skipped or failed in {path}")


def check_report(path, sweep, plan, product, rom, hdf):
    remaining = plan.copy()
    with path.open(encoding="utf-8-sig") as stream:
        for line in stream:
            row = json.loads(line)
            case = key(row)
            require(case in remaining, f"Duplicate or unexpected {case}")
            remaining.remove(case)
            require(row["Product"] == product and row["Sha256"] == rom, f"Wrong ROM {case}")
            require(row["Error"] is None and not row.get("Skipped") and not row.get("TimedOut"),
                    f"{case} failed or skipped: {row['Error']}")
            limit = 1200 if sweep == "desktop" else 300
            require(type(row["Fields"]) is int and 0 < row["Fields"] <= limit, f"Timeout {case}")
            if sweep == "desktop":
                require(row["HdfSha256"] == hdf and all(row[k] for k in ("Port", "Screen", "Window")),
                        f"Desktop not ready or disk changed {case}")
            else:
                require(row["Takeover"] is True, f"Boot failed {case}")
                if sweep == "exec":
                    require(row["Exec"]["Status"] == 0, f"Exec failed {case}")
    require(not remaining, f"Missing {len(remaining)} configurations: {sorted(remaining)[:3]}")


def save(path, data):
    path.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")


def run_test(test, sweep, evidence, env, timeout):
    method = TESTS[sweep]
    trx = evidence / (sweep + ".trx")
    command = ["dotnet", "vstest", str(test),
               "--TestCaseFilter:FullyQualifiedName=CopperScreen.Tests.CopperStartConfigurationTests." + method,
               "--Logger:trx;LogFileName=" + trx.name, "--ResultsDirectory:" + str(evidence)]
    save(evidence / (sweep + ".command.json"), {
        "command": command, "timeoutSeconds": timeout,
        "environment": {k: v for k, v in env.items() if k.startswith("COPPERSCREEN_")}})
    print("Running", method, flush=True)
    subprocess.run(command, env=env, cwd=ROOT, timeout=timeout, check=True)
    check_trx(trx, method)


def check_samples(folder):
    for name, sha in SAMPLES.items():
        path = folder / name
        require(path.is_file() and not path.is_symlink() and digest(path) == sha,
                f"Missing or changed sample: {name}")


def qualify(archive, tests, work, evidence, args):
    evidence.mkdir()
    package = work / "package"
    if archive.name.endswith(".tar.gz"):
        shutil.unpack_archive(archive, package, filter="data")
    else:
        require(archive.suffix == ".zip", "Expected .zip or .tar.gz")
        shutil.unpack_archive(archive, package)
    dll, = package.rglob("CopperScreen.dll")
    app = dll.parent
    check_samples(app / "Samples")
    mini = app / "ROM/CopperStart-Mini.rom"
    product = "Mini" if mini.is_file() else "Full"
    if args.itch_channel:
        require(archive.suffix == ".zip" and app == package and (app / ".itch.toml").is_file(),
                "itch.io requires a Windows ZIP with a root launch manifest")
        require((args.itch_channel == "windows-x64") == (product == "Full"), "Wrong itch.io channel")
    if args.github:
        require(product == "Mini", "GitHub releases only distribute Mini")
    # Keep packaged assemblies separate from shared build outputs and other candidates.
    runner = work / "runner"
    shutil.copytree(tests.parent, runner)
    for name in ("CopperScreen", "CopperMod.Amiga.Lightweight", "Copper68k"):
        require(all((base / (name + ".dll")).is_file() for base in (app, runner)), f"Missing {name}")
    for source in app.glob("*.dll"):
        if (runner / source.name).is_file() and source.name.startswith("Copper"):
            shutil.copyfile(source, runner / source.name)
    inputs = work / "inputs"
    inputs.mkdir()
    rom = inputs / f"CopperStart-{product}.rom"
    if product == "Mini":
        shutil.copyfile(mini, rom)
    env = {k: v for k, v in os.environ.items() if not k.upper().startswith("COPPERSCREEN_")}
    env.update(COPPERSCREEN_COPPERSTART_PAIR=str(inputs), COPPERSCREEN_RELEASE_PRODUCT=product,
               COPPERSCREEN_MATRIX_WORKERS=str(args.workers), COPPERSCREEN_RELEASE_VERSION=args.version)
    plan_path = evidence / "plan.json"
    run_test(runner / tests.name, "plan", evidence,
             dict(env, COPPERSCREEN_RELEASE_PLAN=str(plan_path)), args.timeout)
    plan = expected(json.loads(plan_path.read_text(encoding="utf-8-sig")))
    firmware = ROOT / "CopperScreen/Firmware"
    hdf = None
    if product == "Full":
        pin = json.loads((firmware / "CopperStartA1200.json").read_text())["sha256"]
        hdf = digest(inputs / "CopperOS.hdf")
        require(hdf == json.loads((firmware / "CopperOsA1200.json").read_text())["Sha256"].upper(),
                "Wrong CopperOS seed")
    else:
        pin = (firmware / "CopperStartMini.sha256").read_text().strip()
    sha = digest(rom)
    require(sha == pin.upper(), "Unqualified ROM")
    result = {"product": product, "rom": sha, "disk": hdf, "expected": len(plan), "passed": {}}
    for sweep in (["matrix", "exec", "desktop"] if hdf else ["matrix", "exec"]):
        report = evidence / (sweep + ".jsonl")
        run_test(runner / tests.name, sweep, evidence,
                 dict(env, **{"COPPERSCREEN_" + sweep.upper() + "_REPORT": str(report)}), args.timeout)
        check_report(report, sweep, plan, product, sha, hdf)
        result["passed"][sweep] = len(plan)
        save(evidence / "results.json", result)
    require(digest(rom) == sha and (not hdf or digest(inputs / "CopperOS.hdf") == hdf),
            "Test inputs changed during qualification")


def gate(args, evidence, work):
    snapshots = work / "archives"
    snapshots.mkdir()
    packages = {}
    samples = work / "samples"
    samples.mkdir()
    for name in SAMPLES:
        shutil.copyfile(ROOT / "CopperScreen/Samples" / name, samples / name)
    check_samples(samples)
    for source in args.archives:
        require(source.name not in packages, "Duplicate archive name")
        target = snapshots / source.name
        shutil.copyfile(source, target)
        packages[source.name] = digest(target)
    build = ["dotnet", "build", "CopperScreen.Lightweight.Tests", "-c", "Release",
             "--artifacts-path", str(work / "build"), "--disable-build-servers"]
    cache = ROOT / "artifacts/packages"
    if cache.is_dir():
        build.append("-p:RestoreAdditionalProjectSources=" + str(cache))
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    save(evidence / "candidate.json", {"runnerCommit": revision, "build": build,
         "archives": packages, "samples": SAMPLES, "version": args.version, "channel": args.itch_channel,
         "github": args.github, "locks": {str(p.relative_to(ROOT)): digest(p)
         for p in ROOT.glob("*/packages.lock.json")}})
    subprocess.run(build, cwd=ROOT, check=True, timeout=args.timeout)
    tests = work / "build/bin/CopperScreen.Lightweight.Tests/release/CopperScreen.Lightweight.Tests.dll"
    for index, name in enumerate(packages):
        qualify(snapshots / name, tests, work / str(index), evidence / name, args)
    files = [snapshots / name for name in packages]
    require(all(digest(p) == packages[p.name] for p in files), "Package changed after qualification")
    check_samples(samples)
    if args.github:
        files.extend(samples / name for name in SAMPLES)
    save(evidence / "passed.json", {p.name: digest(p) for p in files})
    if args.itch_channel:
        subprocess.run(["butler", "push", str(files[0]),
                        "copperworx/copperscreen:" + args.itch_channel,
                        "--userversion", args.version], check=True)
    elif args.github:
        subprocess.run(["gh", "release", "create", "v" + args.version, "--verify-tag",
                        "--repo", "ilehtoranta/CopperScreen", *map(str, files)], check=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archives", type=Path, nargs="+")
    parser.add_argument("--version", required=True)
    parser.add_argument("--workers", type=int, default=1)
    parser.add_argument("--timeout", type=int, default=86400, help="Seconds per build or sweep")
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--itch-channel", choices=["windows-x64", "windows-x64-demo", "windows-x64-demo-r2"])
    group.add_argument("--github", action="store_true")
    args = parser.parse_args()
    require(re.fullmatch(r"\d+\.\d+\.\d+", args.version), "Expected numeric release version")
    require(args.workers > 0 and args.timeout > 0, "Workers and timeout must be positive")
    require(not args.itch_channel or len(args.archives) == 1, "One ZIP per itch.io channel")
    evidence = ROOT / "artifacts" / ("release-gate-" + uuid.uuid4().hex)
    evidence.mkdir(parents=True)
    print("Release evidence:", evidence, flush=True)
    base = Path("D:/Codex") if os.name == "nt" else None
    if base:
        os.environ.update(TEMP=str(base), TMP=str(base), TMPDIR=str(base))
    with tempfile.TemporaryDirectory(dir=base, prefix="copperscreen-release-") as directory:
        gate(args, evidence, Path(directory))
    print("All required configuration checks passed.")


if __name__ == "__main__":
    try:
        main()
    except Exception as exc:
        sys.exit(f"Release stopped: {exc}")
