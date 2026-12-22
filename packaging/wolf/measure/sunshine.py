"""Windows Sunshine app entries, probe supervisor and Moonlight trials."""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess as sp
import sys
import time
import uuid

import live
import probe

PROFILES = {"pal": "default", "ntsc": "lightweight-a500-ntsc-kickstart13"}


def title(standard, fields=10, latest=False, prediction=None):
    if latest == 4 and prediction != "parallel":
        raise ValueError("Phase 25 requires parallel prediction")
    if latest in (3, 4) and (standard != "pal" or fields != 2 or not prediction):
        raise ValueError("PAL refill requires a two-field prediction probe")
    if latest == 2 and (standard != "ntsc" or fields != 2):
        raise ValueError("Animation pacing requires NTSC and two audio fields")
    if latest and fields not in (2, 3):
        raise ValueError("Latest presentation requires two or three audio fields")
    base = f"CopperScreen Probe {standard.upper()} a{fields}-v{int(latest)}"
    return f"{base} {prediction}" if prediction else base


def check_media(args):
    for path in (args.exe, args.rom, args.disk):
        if not path.is_file():
            raise ValueError(f"Missing file {path}")
    if args.disk.read_bytes() != probe.build():
        raise ValueError("Expected the generated stream.adf")
    if args.status.exists() and not args.status.is_file():
        raise ValueError("Expected a status file path")
    if not args.status.parent.is_dir() or args.status.suffix.lower() != ".json":
        raise ValueError("Supply a dedicated session.json in an existing host directory")


def entries(args):
    check_media(args)
    directory = str(args.exe.resolve().parent)
    def app(name, command):
        parts = list(map(str, command))
        if any(any(c in item for c in '"$%&|<>^\r\n') for item in parts):
            raise ValueError("Unsupported expansion or shell character in Sunshine path")
        return {"name": name, "cmd": sp.list2cmdline(parts), "working-dir": directory,
                "auto-detach": False, "wait-all": True}
    prediction = getattr(args, "prediction", None)
    apps = [] if prediction else [app("CopperScreen", [args.exe.resolve()])]
    extra = ["--prediction", prediction, "--probe-cpus", args.probe_cpus] if prediction else []
    latest = getattr(args, "latest", False)
    for fields in getattr(args, "audio_fields", [10]):
        for standard in (("pal",) if latest in (3, 4) else ("ntsc",) if latest == 2 else PROFILES):
            apps.append(app(title(standard, fields, latest, prediction), [Path(sys.executable).with_name("pythonw.exe"),
                        Path(__file__).resolve(), "host", "--standard", standard, "--fields", fields,
                        *(["--pal-guard"] if latest == 4 else ["--pal-refill"] if latest == 3 else ["--paced"] if latest == 2 else ["--latest"] if latest else []),
                        "--exe", args.exe.resolve(), "--rom", args.rom.resolve(),
                        "--disk", args.disk.resolve(), "--status", args.status.resolve(), *extra]))
    return {"apps": apps}


def request(standard, env, fields=10, latest=False, prediction=None):
    mode = {k: int(env["SUNSHINE_CLIENT_" + k.upper()]) for k in ("width", "height", "fps")}
    if (env["SUNSHINE_APP_NAME"] != title(standard, fields, latest, prediction) or env["SUNSHINE_CLIENT_HDR"] != "false"
            or env["SUNSHINE_CLIENT_AUDIO_CONFIGURATION"] != "2.0"
            or (latest in (2, 3, 4) and mode["fps"] != 60)
            or mode["fps"] not in ((50, 60, 100, 120) if standard == "pal" else (60, 120))):
        raise ValueError("Expected matching SDR stereo Sunshine probe session")
    return dict(standard=standard, audio=fields, latest=int(latest), **mode)


def encoders():
    import pynvml as nv
    import psutil
    try:
        nv.nvmlInit()
        try:
            pids = {p.pid for p in psutil.process_iter(["name"])
                    if (p.info["name"] or "").lower() == "sunshine.exe"}
            rows = []
            for i in range(nv.nvmlDeviceGetCount()):
                gpu = nv.nvmlDeviceGetHandleByIndex(i)
                for s in nv.nvmlDeviceGetEncoderSessions(gpu):
                    if s.pid in pids:
                        rows.append(dict(pid=s.pid, gpu=i, id=s.sessionId, width=s.hResolution,
                                         height=s.vResolution, fps=s.averageFps,
                                         codec={0: "H.264", 1: "HEVC", 2: "AV1"}.get(s.codecType)))
            return rows
        finally:
            nv.nvmlShutdown()
    except nv.NVMLError:
        return None


def pads():
    import hid
    return [dict(product=d["product_id"]) for d in hid.enumerate(0x054c, 0)
            if d["product_id"] in (0x05c4, 0x09cc) and d["usage_page"] == 1 and d["usage"] == 5]


def publish(path, state):
    # Only replace our own status file. A reader may briefly prevent replacement on Windows.
    if path.exists() and json.loads(path.read_text()).get("source") != "CopperScreen/6":
        raise ValueError("Refusing to overwrite unrelated JSON")
    tmp = path.with_name(state["session"] + ".tmp")
    with tmp.open("x") as output:
        json.dump(state, output)
    try:
        for attempt in range(10):
            try:
                tmp.replace(path)
                return
            except PermissionError:
                if attempt == 9:
                    raise
                time.sleep(0.02)
    finally:
        tmp.unlink(missing_ok=True)


def host(args):
    from windows_io import foreground, display
    check_media(args)
    fields = getattr(args, "fields", 10)
    latest = getattr(args, "latest", False)
    prediction = getattr(args, "prediction", None)
    state = dict(source="CopperScreen/6", session=uuid.uuid4().hex, sequence=0, active=False,
                 **request(args.standard, os.environ, fields, latest, prediction))
    publish(args.status, state)
    command = [args.exe, "--profile", PROFILES[args.standard], "--kickstart", args.rom,
               "--floppy-sounds", "off", args.disk]
    env = dict(os.environ, COPPERSCREEN_SUNSHINE_AUDIO_FIELDS=str(fields),
               COPPERSCREEN_SUNSHINE_LATEST_FRAME=str(0 if latest in (3, 4) else int(latest)))
    if prediction:
        report = args.status.with_name(state["session"] + ".json")
        env.update(COPPERSCREEN_PROBE_REPORT=str(report.resolve()), COPPERSCREEN_PROBE_MODE=prediction,
                   COPPERSCREEN_PROBE_CPUS=args.probe_cpus)
        env["COPPERSCREEN_PAL_GUARD"] = "1" if latest == 4 else "0"
        env["COPPERSCREEN_PAL_REFILL"] = "1" if latest in (3, 4) else "0"
        env["COPPERSCREEN_PAL_RESPONSIVE"] = "1" if (
            args.standard == "pal" and fields == 2 and latest in (1, 3, 4) and state["fps"] == 60) else "0"
    with sp.Popen(command, cwd=args.exe.parent, env=env) as child:
        try:
            while child.poll() is None:
                state.update(pid=child.pid, active=True, focused=bool(foreground(child.pid)),
                             display=display(), pads=pads(), nvenc=encoders(), sequence=state["sequence"] + 1)
                if prediction and report.exists():
                    state["prediction"] = json.loads(report.read_text())
                publish(args.status, state)
                time.sleep(0.75)
        finally:
            live.client.stop(child)
            publish(args.status, dict(state, active=False))
        return child.returncode


def main(argv):
    if argv[:1] == ["run"]:
        opts = live.parse(argv, windows=True)
        from windows_client import record
        matrix = list(live.cases(opts.fps, opts.policy, opts.repeat))
        for spec in matrix:
            spec["label"] += "-windows-" + opts.input
        return live.run(opts, matrix, record)
    parser = argparse.ArgumentParser(description=__doc__, epilog="Use run --help for client options.")
    modes = parser.add_subparsers(dest="mode", required=True)
    apps = modes.add_parser("apps", help="generate a new Sunshine apps fragment")
    apps.add_argument("--out", type=Path, required=True)
    apps.add_argument("--audio-fields", type=int, nargs="+", choices=[2, 3, 4, 10], default=[10])
    supervisor = modes.add_parser("host", help="started by Sunshine only")
    supervisor.add_argument("--standard", choices=PROFILES, required=True)
    supervisor.add_argument("--fields", choices=[2, 3, 4, 10], type=int, default=10)
    for mode in (apps, supervisor):
        mode.add_argument("--prediction", choices=["ordinary", "parallel"])
        mode.add_argument("--probe-cpus", help="group 0 logical processors for owner,hold,toggle[,toggle]")
        presentation = mode.add_mutually_exclusive_group()
        presentation.add_argument("--latest", action="store_true", help="latest completed frame, requires two or three audio fields")
        presentation.add_argument("--pal-guard", dest="latest", action="store_const", const=4,
                                  help="Phase 25 guarded PAL refill and queued presentation")
        presentation.add_argument("--pal-refill", dest="latest", action="store_const", const=3,
                                  help="PAL queued video with delayed audio refill at 60 fps")
        presentation.add_argument("--paced", dest="latest", action="store_const", const=2,
                                  help="NTSC 60 fps animation pacing, requires two audio fields")
        for arg in ("exe", "disk", "rom", "status"):
            mode.add_argument("--" + arg, type=Path, required=True)
    args = parser.parse_args(argv)
    if bool(args.prediction) != (args.probe_cpus is not None) or (args.probe_cpus is not None and
            not re.fullmatch(r"[0-9]+,[0-9]+,[0-9]+(?:,[0-9]+)?", args.probe_cpus)):
        parser.error("use --prediction with --probe-cpus N,N,N[,N]")
    if args.latest == 4 and (not args.probe_cpus or len(args.probe_cpus.split(",")) != 4):
        parser.error("--pal-guard requires four processors")
    if args.mode == "host":
        return host(args)
    fragment = entries(args)
    with args.out.open("x", encoding="utf-8") as output:
        json.dump(fragment, output, indent=2)
    return 0


if __name__ == "__main__":
    try:
        if sys.platform != "win32" or sys.maxsize < 2**32:
            raise RuntimeError("Use x64 Windows Python")
        sys.exit(main(sys.argv[1:]))
    except (OSError, RuntimeError, ValueError, KeyError, sp.SubprocessError) as error:
        print(error, file=sys.stderr)
        sys.exit(2)
