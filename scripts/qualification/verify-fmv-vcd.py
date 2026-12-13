"""Verify the console's native FMV player on the two prepare-fmv-vcd.py fixtures."""
import argparse
from pathlib import Path
from native_proof import NativeProof, digest, require


def pad(events):
    return [{"Frame": field, "Cd32ButtonsPort1": button} for field, button in events]


def measure(replay, ntsc=False, pause=False, missing_word=False, cross=False):
    # ntsc refers to the source. When crossed, the motherboard clock
    # follows the other standard. Do not mix these results with matched play.
    display_ntsc = ntsc != cross
    frequency = 7159090 if display_ntsc else 7093790
    expected = 720 if ntsc else 600
    if cross:
        # CL450 table 15-1 treats PAL video as 24 Hz on the NTSC output.
        # With packet synchronization, only B-pictures behind the running
        # SCR by more than 3000 ticks can be dropped to make up the time.
        order = [line.split() for line in replay.lines if line.startswith("FMV ")
                 and line.split()[2] in ("PIC", "DROP")]
        require(len(order) == expected, f"Incomplete conversion of {expected} pictures in {replay.path}")
        drops = [row for row in order if row[2] == "DROP"]
        require(len(drops) == (0 if ntsc else 24), "Unexpected conversion cadence")
        require(all(int(row[3], 16) == 3 and int(row[5], 16) - (1 << 64) < -3000 for row in drops),
                "Skipped a reference picture or an on-time B-picture")
        ticks = 3003 if ntsc else 3600
        origins = [int(row[5], 16) - ticks * n for n, row in enumerate(order)
                   if row[2] == "PIC" and int(row[5], 16) < (1 << 33)]
        require(len(origins) >= expected - 64 and len(set(origins)) == 1, "Discontinuous video PTS")
        expected -= len(drops)
    if missing_word:
        # One incomplete picture and the presentation reference behind it.
        expected -= 2
    frames = [line for line in replay.lines if line.startswith("FMV ") and " PIC " in line]
    require(len(frames) == expected, f"Expected {expected} pictures in {replay.path}, saw {len(frames)}")
    require(all(int(line.split()[4], 16) == index for index, line in enumerate(frames, 1)),
            f"Picture count discontinuity in {replay.path}")
    forbidden = {"BAD", "HOLD"} if cross else {"BAD", "HOLD", "DROP"}
    require(not any(line.split()[2] in forbidden for line in replay.lines
                    if line.startswith("FMV ")), f"Decoder error or discontinuity in {replay.path}")
    tail = replay.lines[replay.lines.index(frames[-1]):]
    require(any(" CMD 08000 " in line for line in tail), f"No idle command in {replay.path}")
    if missing_word:
        gaps = [line.split() for line in tail if " STARVE " in line]
        require(len(gaps) == 1 and int(gaps[0][5], 16) - int(gaps[0][4], 16) == 2,
                f"Expected exactly one outstanding video word in {replay.path}")
        require(not any(" END " in line for line in replay.lines), "Underflow produced a spurious end")
    else:
        require(any(" END " in line and int(line.split()[4], 16) == expected for line in tail),
                f"Missing sequence end in {replay.path}")
    flashes, pulses = [], []
    bright = sounding = False
    for field, cycle, width, height, white, samples, first, peak, energy in replay.series():
        start = cycle / frequency - samples / 48000
        if white >= 900 and not bright:
            flashes.append((field, start))
        if first >= 0 and not sounding:
            pulses.append((field, start + first / 48000))
        if pause and 940 <= field <= 1056:
            require(first < 0, f"Tone during pause at field {field}")
        bright, sounding = white >= 900, first >= 0
    require(len(flashes) == len(pulses) == 24,
            f"Expected 24 matched cues in {replay.path}, got {len(flashes)} flashes and {len(pulses)} tones")
    if pause:
        # Firmware startup time affects which cue surrounds the button presses.
        # A pause from field 935 to 1060 extends exactly one 50-field interval.
        paused = 0
        for (start, _), (stop, _) in zip(flashes, flashes[1:]):
            spans_pause = start <= 935 and stop >= 1060
            paused += int(spans_pause)
            expected_gap = 175 if spans_pause else 50
            require(abs(stop - start - expected_gap) <= 2,
                    f"Unexpected cue interval {start}..{stop} during the pause test")
        require(paused == 1, "The play button did not hold one cue across the pause")
    # At 30000/1001 fps, the first picture at or after second n is 30*n.
    # Its authored PTS is n milliseconds later than the tone during this 24 s clip.
    deviations = [(picture[1] - sound[1]) * 1000 - (i if ntsc else 0)
                  for i, (picture, sound) in enumerate(zip(flashes, pulses))]
    if cross:
        # One coded picture on the authored source. The normal matching
        # case below has a tighter one-field limit and its own drift test.
        limit = 1001 / 30 if ntsc else 40
        require(max(map(abs, deviations)) <= limit, f"Cross-standard cues over a picture apart in {replay.path}")
        print(f"Cross-standard playback, {expected} pictures, {len(drops)} late B-pictures skipped, "
              f"24 cue offsets from {min(deviations):.2f} to {max(deviations):.2f} ms")
        return
    limit = 1001 / 60 if ntsc else 20.1
    require(max(map(abs, deviations)) <= limit, f"Over one field of sync error in {replay.path}")
    require(abs(deviations[-1] - deviations[0]) <= (limit if pause else 1.0), "Accumulated A/V drift")
    print(f"{expected} pictures, 24 cue offsets from {min(deviations):.2f} to {max(deviations):.2f} ms")


def drive_states(replay):
    observations = {}
    for line in replay.lines:
        if line.startswith("CD ") and " FMV " in line:
            parts = line.split()
            observations[int(parts[1])] = (parts[parts.index("clock") - 1], int(parts[parts.index("LBA") + 1]),
                                           int(parts[parts.index("picture") + 1]))
    return observations


def stop_and_restart(replay):
    observations = drive_states(replay)
    active, idle, still, playing = (observations[n] for n in [1010, 1100, 1200, 1500])
    require(active[0] == "Playing" and active[2] > 100, "Player did not start")
    require(idle == still and idle[0] == "Stopped" and idle[2] == 0,
            "Blue did not stop the player and release the picture")
    require(playing[0] == "Playing" and playing[1] < active[1] and 0 < playing[2] < active[2],
            "Play did not restart from the beginning with the same disc inserted")
    print("Blue stopped playback and Play restarted the track")


def controls(replay):
    observations = drive_states(replay)
    a, b = observations[946], observations[1050]
    require(a[0] == b[0] == "Paused" and a[2] == b[2] > 0, "Picture advanced during pause")
    require(observations[1180][0] == "Playing" and observations[1180][2] > a[2], "Resume failed")
    require(observations[1310][1] > observations[1180][1] + 350, "No forward seek")
    require(observations[1480][1] < observations[1390][1] - 100, "No reverse seek")
    require(observations[1580][0] == "Playing" and observations[1580][2] > 1, "No pictures after seek")
    require(observations[1750][0] == "Stopped" and observations[1750][2] == 0, "Eject did not stop the player")
    print("Pause, resume, forward and reverse seeks, resumed playback and ejection passed")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ("runner", "rom", "extended-rom", "fmv-rom", "pal", "ntsc", "directory"):
        parser.add_argument("--" + key, required=True, type=Path)
    for name in ("pal", "ntsc"):
        parser.add_argument("--unterminated-" + name, type=Path,
                            help="Optional original FFmpeg fixture with an incomplete final word")
    opt = parser.parse_args()
    proof = NativeProof(opt.runner, opt.directory)
    console = ["--cd32", "--rom", opt.rom.resolve(strict=True),
               "--extended-rom", opt.extended_rom.resolve(strict=True)]
    board = ["--fmv-rom", opt.fmv_rom.resolve(strict=True)]
    for ntsc in [False, True]:
        mode = "ntsc" if ntsc else "pal"
        cue = (opt.ntsc if ntsc else opt.pal).resolve(strict=True) / "signals.cue"
        print(mode, "signals.bin", digest(cue.with_suffix(".bin")))
        common = [*console, "--cd", cue, "--video-standard", mode]
        probe = [*common, *board, "--fmv-trace", "--signal-probe"]
        measure(proof.run(mode, probe, 2750 if ntsc else 2180), ntsc)
        display = "pal" if ntsc else "ntsc"
        crossed = [*console, "--cd", cue, "--video-standard", display, *board, "--fmv-trace", "--signal-probe"]
        measure(proof.run(f"{mode}-in-{display}", crossed, 2320 if ntsc else 2860), ntsc, cross=True)
        raw = opt.unterminated_ntsc if ntsc else opt.unterminated_pal
        if raw:
            original = raw.resolve(strict=True) / "signals.cue"
            print("unterminated", mode, "signals.bin", digest(original.with_suffix(".bin")))
            args = [*console, "--cd", original, "--video-standard", mode, *board, "--fmv-trace", "--signal-probe"]
            measure(proof.run(mode + "-unterminated", args, 2750 if ntsc else 2180), ntsc, missing_word=True)
        if ntsc:
            continue
        baseline = proof.run("no-board", [*common, "--cd-trace"], 750)
        require(all(" FMV " not in row for row in baseline.lines if row.startswith("CD ")),
                "Unspecified expansion was active")
        pause = pad([(0, 0), (935, 1), (949, 0), (1060, 1), (1074, 0)])
        inputs = proof.script("pause", pause)
        measure(proof.run("pause", probe, 2280, ["--input-script", inputs]), pause=True)
        seek = pause + pad([(1190, 4), (1260, 0), (1390, 2), (1450, 0)]) + [{"Frame": 1650, "EjectCd": True}]
        controls(proof.run("seek", probe, 1880, ["--input-script", proof.script("seek", seek), "--cd-trace",
                                                   "--boot-probe", proof.directory / "seek-fields",
                                                   "--boot-probe-interval", "250"]))
        stop = pad([(0, 0), (1040, 32), (1060, 0), (1300, 1), (1320, 0)])
        stop_and_restart(proof.run("stop", probe, 1620, ["--input-script", proof.script("stop", stop), "--cd-trace"]))
        proof.resume("playing", [*common, *board], 936, 104)
        proof.resume("paused", [*common, *board, "--input-script", inputs], 968, 165)


if __name__ == "__main__":
    main()
