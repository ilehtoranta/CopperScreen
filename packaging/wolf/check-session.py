#!/usr/bin/python3
"""Inspect one running app container from the session user's point of view."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys


def probe_settings(proc):
    """Verify the actual child arguments and disk before driving remote input."""
    env = dict(item.split(b"=", 1) for item in (proc / "environ").read_bytes().split(b"\0") if b"=" in item)
    args = (proc / "cmdline").read_bytes().rstrip(b"\0").split(b"\0")
    standard = env[b"COPPERSCREEN_STANDARD"].decode()
    profile = {"pal": b"default", "ntsc": b"lightweight-a500-ntsc-kickstart13"}[standard]
    if args[1:] != [b"--profile", profile, b"--kickstart", env[b"COPPERSCREEN_KICKSTART"], env[b"COPPERSCREEN_DISK"]]:
        raise ValueError("Unexpected CopperScreen boot arguments")
    disk = Path(os.fsdecode(args[-1]))
    if (disk.stat().st_size != 901120 or hashlib.sha256(disk.read_bytes()).hexdigest() !=
            "c3115c95397aef09c9e1c19aec133e316d81b387c1bbd9ffc0fd6429bfb8a696"):
        raise ValueError("Expected the unmodified Wolf measurement disk")
    return dict(standard=standard, audio=int(env[b"COPPERSCREEN_WOLF_AUDIO_FIELDS"]),
                latest=int(env[b"COPPERSCREEN_WOLF_LATEST_FRAME"]), fps=int(env[b"GAMESCOPE_REFRESH"]),
                width=int(env[b"GAMESCOPE_WIDTH"]), height=int(env[b"GAMESCOPE_HEIGHT"]), pid=int(proc.name))


def pulse_list(kind):
    return json.loads(subprocess.check_output(
        ["pactl", "--format=json", "list", kind], timeout=5))


def check_audio(sink, pid):
    targets = {s["index"] for s in pulse_list("sinks") if s["name"] == sink}
    for stream in pulse_list("sink-inputs"):
        if (stream["sink"] in targets and
                str(stream["properties"].get("application.process.id")) == str(pid) and
                stream["channel_map"] == "front-left,front-right" and
                not stream["corked"] and not stream["mute"]):
            print(f"CopperScreen has an active stereo stream on {sink}.")
            return True
    print(f"No active, unmuted CopperScreen stereo stream on {sink}. Start the Amiga and unpause.")
    return False


def wolf_pads():
    pads = []
    for device in Path("/dev").glob("hidraw*"):
        info = Path("/sys/class/hidraw") / device.name / "device/uevent"
        try:
            identity = info.read_text()
        except FileNotFoundError:
            continue  # The device can disappear during enumeration.
        if "HID_NAME=Wolf DualSense" in identity:
            pads.append(dict(node=device.name, accessible=os.access(device, os.R_OK | os.W_OK)))
    return pads


def check_pad():
    for pad in wolf_pads():
        if pad["accessible"]:
            print(f"Virtual DualSense is accessible at /dev/{pad['node']}.")
            return True
    print("No accessible Wolf DualSense. Check the client's PS override and host uhid setup.")
    return False


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--pad", action="store_true", help="also require Wolf's virtual DualSense")
    parser.add_argument("--probe", action="store_true", help="verify the live test boot and print its settings")
    parser.add_argument("--pad-state", action="store_true", help="include Wolf HID nodes in probe evidence")
    args = parser.parse_args()
    if args.pad_state and not args.probe:
        parser.error("--pad-state requires --probe")
    if os.geteuid() == 0:
        sys.exit("Run docker exec with --user retro to test the app's permissions.")
    for proc in Path("/proc").glob("[0-9]*"):
        try:
            if os.readlink(proc / "exe") == "/opt/copperscreen/CopperScreen":
                break
        except (FileNotFoundError, PermissionError):
            continue
    else:
        sys.exit("CopperScreen is not running.")
    audio_ok = check_audio(os.environ["PULSE_SINK"], proc.name)
    pad_ok = not args.pad or check_pad()
    if args.probe:
        try:
            settings = probe_settings(proc)
            if args.pad_state:
                settings["pads"] = wolf_pads()
            print(json.dumps(settings))
        except (OSError, KeyError, ValueError) as error:
            sys.exit(f"Invalid probe session: {error}")
    return 0 if audio_ok and pad_ok else 1


if __name__ == "__main__":
    sys.exit(main())
