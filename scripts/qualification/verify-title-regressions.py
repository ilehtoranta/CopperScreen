"""Verify native scenes with local media. No ROMs, images or keys are included."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import struct

from native_proof import NativeProof, digest, require
from qualification_media import Firmware, cartridge, cannon_disc, cd32, checked_tracks, sleepwalker_media, spooky_media


def read_trace(path, field):
    trace = json.loads(path.read_text(encoding="utf-8-sig"))
    require(trace["Field"] == field and trace["End"]["Field"] == field, f"Wrong field in {path}")
    return trace


def plane_lines(trace):
    lines = {}
    for transfer in trace["Transfers"]:
        if transfer["Owner"] == "Bitplane":
            planes = lines.setdefault(transfer["Beam"]["Line"], {})
            planes.setdefault(transfer["Channel"], []).append(transfer)
    return lines


def frame_path(folder, field):
    return folder / f"frame-{field:06d}"


def registers(folder, field):
    return json.loads(frame_path(folder, field).with_suffix(".json").read_text(encoding="utf-8-sig"))


class Raster:
    """Get full, unscaled BGR samples from the top-down runner capture."""
    def __init__(self, path):
        bitmap = path.read_bytes()
        width, height, planes, bits = struct.unpack_from("<iiHH", bitmap, 18)
        require(bitmap[:2] == b"BM" and width == 1816 and height < 0 and planes == 1 and bits == 32,
                f"Expected a PAL 32-bit top-down picture in {path}")
        self.data = memoryview(bitmap)[struct.unpack_from("<I", bitmap, 10)[0]:]
        self.width = width
        self.height = -height
        require(len(self.data) == 4 * width * self.height, f"Truncated picture in {path}")

    def color(self, x, y):
        p = 4 * (y * self.width + x)
        return int.from_bytes(self.data[p:p + 3], "little")


def color12(value):
    return sum(((value >> (4 * channel)) & 15) * 17 << (8 * channel) for channel in range(3))


def check_hud(folder, trace):
    lines = plane_lines(trace)
    video = Raster(frame_path(folder, 7500).with_suffix(".bmp"))
    copper = [event for event in trace["Copper"] if event["WroteRegister"]]
    header = {event["Instruction"]["First"]: event["Instruction"]["Second"]
              for event in copper if event["Beam"]["Line"] == 0}
    require([header[key] for key in (0x8e, 0x90, 0x92, 0x94, 0x100, 0x108, 0x10a)]
            == [0x2e91, 0xa1, 0x40, 0xbc, 0x3200, 0, 0], "Wrong status bar display registers")
    starts = [(header[0xe0 + 4*i] << 16) | header[0xe2 + 4*i] for i in range(3)]
    require(starts == [0xf7196, 0xf73b6, 0xf75d6], "Wrong HUD plane pointers")
    require(all(line not in lines for line in (45, 62, 63)), "Unexpected DMA outside the HUD")
    require(len(lines[64]) == 7, "Missing playfield below the HUD")
    palette = [0] * 8
    for line in range(46, 62):
        planes = lines[line]
        require(set(planes) == {0, 1, 2}, f"HUD plane count on line {line}")
        for index, first in enumerate((72, 68, 70)):
            words = planes[index]
            expected = starts[index] + 34 * (line - 46)
            require(len(words) == 17, f"Wrong fetch count on line {line} plane {index}")
            for n, word in enumerate(words):
                require(word["Bits"] == 16 and word["Beam"]["ColorClock"] == first + 8*n
                        and word["Address"] == expected + 2*n,
                        f"HUD DMA mismatch on line {line} plane {index} fetch {n}")
        # Replay the executed palette writes over the actual DMA words. One
        # lores pixel spans four full-resolution samples. Test both edges too.
        for x in range(272):
            while copper:
                beam = copper[0]["Beam"]
                if (beam["Line"], 2 * beam["ColorClock"]) > (line, x + 145):
                    break
                word = copper.pop(0)["Instruction"]
                if 0x180 <= word["First"] < 0x190:
                    palette[(word["First"] - 0x180) // 2] = color12(word["Second"])
            index = sum(((planes[i][x//16]["Data"] >> (15 - x%16)) & 1) << i for i in range(3))
            require(all(video.color((145 + x)*4 + n, line) == palette[index] for n in range(4)),
                    f"HUD pixels on line {line}, x {x}")
        require(video.color(579, line) == video.color(1668, line) == 0, f"HUD border on line {line}")
    print("Sleepwalker matched 16 rows of 272 pixels, 816 DMA words and both borders")


def check_cdxl(iso, folder, field, index):
    # This edition uses HAM8 CDXL. Its first six stored planes carry data,
    # then two control planes. The display shuffles these into AGA order.
    size = 62170
    with iso.open("rb") as file:
        file.seek(0x156800 + index * size)
        chunk = file.read(size)
    require(len(chunk) == size and chunk[0:2] == b"\1\1"
            and int.from_bytes(chunk[2:6], "big") == size
            and struct.unpack_from(">5H", chunk, 14) == (320, 180, 8, 128, 4410),
            "Wrong CDXL edition")
    palette = [color12(value) for value, in struct.iter_unpack(">H", chunk[32:160])]
    image = Raster(frame_path(folder, field).with_suffix(".bmp"))
    shifts = (0, 0, 16, 8)
    for y in range(180):
        held = palette[0]
        for group in range(40):
            start = 160 + y * 40 + group
            planes = chunk[start:start + 57600:7200]
            for bit in range(7, -1, -1):
                code = sum((plane >> bit & 1) << i for i, plane in enumerate(planes))
                operation = code >> 6
                if operation:
                    shift = shifts[operation]
                    held = (held & ~(0xfc << shift)) | ((code & 63) << (shift+2))
                else:
                    held = palette[code]
                x = 8*group + 7-bit
                require(all(image.color(516 + 4*x + sample, 82 + y) == held for sample in range(4)),
                        f"Field {field}, CDXL frame {index}, x {x} line {y}")
    print(f"Gods field {field} matched all 180 HAM8 lines of CDXL frame {index}")


GODS_ISO = "3d20151840bb8668e8c29e62002cc0ef9defa7646472931c5aab95bdfe73649a"
GODS_FIXTURE = "ff396b499f1b0e3e09e3b6f91a95e9f51e69cec5ffa95634ab2b368a8c31a2fe"


def level_three_copy(iso, directory):
    # This release begins with empty saved passwords. Set exactly one slot
    # in the high-score sector of GODSDATA on a private copy. The CD boot
    # files, executables and original image remain byte-for-byte unchanged.
    require(digest(iso) == GODS_ISO, "Unexpected Gods disc edition")
    data = bytearray(iso.read_bytes())
    require(data[0x62c00:0x62c07] == b"godsd2\0" and data[0x62d9b:0x62da8] == b"hiscores.bin\0"
            and not any(data[0x60200:0x60400]), "Expected empty high scores")
    offset = 0x60200 + 200 + 8
    # The game's $681e encoder XORs three A=1 letters plus NUL with 'kets'.
    data[offset:offset+4] = (0x0d070200 ^ 0x6b657473).to_bytes(4, "big")
    path = directory / "gods-level-three.iso"
    with path.open("xb") as file:
        file.write(data)
    require(digest(path) == GODS_FIXTURE and digest(iso) == GODS_ISO, "Wrong level-three fixture")
    return path


def gods_password():
    # A simultaneous mouse click dismisses the CDXL player; use normal guest
    # controller input for the menu, password grid, shop and first platform.
    events = [pad(1), pad(1080, 16, 64, MouseButtons=1), pad(1100)]
    for field in (2600, 3750, 4000, 4080):
        events.extend((pad(field, 2) if field == 4000 else pad(field, 16, 64),
                       pad(field + (7 if field == 4000 else 12))))
    x = y = 0
    now = 4330
    for letter in "MGB!":
        cell = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789?<-!".index(letter)
        dx, dy = cell % 8 - x, cell // 8 - y
        x, y = cell % 8, cell // 8
        actions = [2 if dy > 0 else 1]*abs(dy) + [8 if dx > 0 else 4]*abs(dx) + [16]
        for key in actions:
            events.extend((pad(now, key, 64 if key == 16 else 0), pad(now+3)))
            now += 20
        now += 14
    return events


def pad(field, stick=0, buttons=0, **extra):
    return dict(Frame=field, JoystickPort1=stick, Cd32ButtonsPort1=buttons, **extra)


def scene(proof, name, options, frames, interval, events=(), inspect=None, extra_fields=()):
    folder = proof.directory / name
    path = folder.with_suffix(".json")
    args = [*options, "--boot-probe", folder, "--boot-probe-interval", str(interval), "--signal-probe"]
    if extra_fields:
        args += ["--boot-probe-fields", ",".join(map(str, extra_fields))]
    if events:
        args += ["--input-script", proof.script(name + "-input", events)]
    if inspect is not None:
        args += ["--inspect-field", str(inspect), path]
    replay = proof.run(name, args, frames)
    require(len(replay.signals) == frames and int(replay.result["completed"]) == frames, f"Incomplete {name}")
    print(f"{name} CPU {replay.result['cpu']} hardware {replay.result['hardware']} output {replay.result['output']}")
    return folder, replay, (read_trace(path, inspect) if inspect is not None else None)


def level_three(proof, roms, iso):
    copy = level_three_copy(iso, proof.directory)
    controls = gods_password()
    controls.extend(pad(*event) for event in [(7980, 8), (8200,), (8210, 2), (8340,),
                                              (8350, 16, 64), (8365,), (8700, 8), (9260,),
                                              (9400, 4), (9450,)])
    folder, replay, trace = scene(proof, "gods-level-three", [*cd32(roms), "--cd", copy],
                                  9950, 50, controls, 9400)
    check_recovery(folder, replay, trace)


def check_recovery(folder, replay, trace):
    def word(field, address):
        with frame_path(folder, field).with_suffix(".chipram").open("rb") as file:
            file.seek(address)
            return int.from_bytes(file.read(2), "big")

    require(all(word(field, 0x1d4) == 3 for field in [5100, 8500, 9300, 9400, 9950]), "Did not reach level three")
    counts = [word(field, 0x224) for field in range(8550, 9951, 50)]
    require(counts[0] == 2 and counts[-1] == 1 and counts == sorted(counts, reverse=True),
            "Did not observe a life lost and a stable respawn")
    death = 8550 + 50 * counts.index(1)
    require(9250 <= death <= 9400, f"Unexpected death interval ending at {death}")
    check_death_audio(replay, trace, death, 9950)
    print(f"Gods reserve lives went from two to one by {death}. Gameplay and Paula output resumed")


def check_death_audio(replay, trace, death, last):
    require(any(t["Owner"] == "Audio" for t in trace["Transfers"]), "No audio DMA after death")
    for start, end in [(death - 100, death), (death, death + 200), (death + 200, last)]:
        window = replay.signals[start-1:end-1]
        peaks = [int(s.split()[8]) for s in window]
        active = sum(peak > 1000 for peak in peaks)
        require(len(window) == end-start and active * 4 > len(window), f"Missing audio in {start}..{end-1}")
        print(f"Gods {start}..{end-1} with {active}/{len(window)} active fields and peak {max(peaks)}")
    images = [replay.signals[i-1].split()[-2] for i in range(death, death+350)]
    require(len(set(images)) > 20, "Frozen picture after death")


def gods_run_inputs():
    events = []
    field = 1
    source = Path(__file__).with_name("gods-stock-three.txt")
    for row in source.read_text(encoding="ascii").splitlines():
        if not row.strip() or row.startswith("#"):
            continue
        first, *steps = row.split()
        require(int(first) == field and steps, f"Unexpected input row at field {field}")
        for step in steps:
            match = re.fullmatch(r"(\.|[ud]?[lr]?f?)([1-9][0-9]*)", step)
            require(match and match[1], f"Invalid pad input {step} at field {field}")
            stick = sum(1 << bit for bit, key in enumerate("udlrf") if key in match[1])
            events.append(pad(field, stick, 64 if stick & 16 else 0))
            field += int(match[2])
    require(field == 137723, "Incomplete Gods input sequence")
    return events


def stock_level_three(proof, roms, iso):
    require(digest(iso) == GODS_ISO, "Unexpected Gods disc edition")
    # Read-only observations from the original release. Each row gives the level,
    # reserve lives, player x/y and health. All play comes from the port 1 script.
    markers = {
        22282: (1, 2, 304, 416, 4), 32173: (1, 0, 1424, 944, 15),
        50628: (1, 0, 3676, 608, 4), 55766: (1, 0, 3788, 384, 24),
        56356: (2, 0, 3888, 112, 4), 61117: (2, 0, 3040, 330, 20),
        68150: (2, 1, 2800, 752, 7), 74247: (2, 0, 784, 448, 24),
        87090: (2, 1, 892, 960, 7), 91426: (2, 1, 1776, 400, 24),
        96666: (2, 1, 2320, 784, 2), 99724: (2, 1, 2352, 944, 2),
        104415: (2, 0, 1608, 400, 16), 109055: (2, 1, 1716, 32, 4),
        116551: (2, 1, 928, 192, 12), 121104: (2, 2, 212, 32, 2),
        126175: (2, 1, 620, 608, 22), 129466: (2, 1, 160, 960, 18),
        133053: (2, 1, 252, 960, 6), 135173: (2, 1, 444, 960, 6),
        135902: (3, 1, 64, 48, 6), 136933: (3, 1, 64, 48, 6),
        137020: (3, 1, 168, 48, 6), 137068: (3, 1, 232, 48, 1),
        137069: (3, 1, 236, 48, 0), 137081: (3, 1, 236, 48, -4),
        137125: (3, 1, 236, 48, -4), 137126: (3, 0, 236, 48, -4),
        137153: (3, 0, 236, 48, -4), 137193: (3, 0, 64, 48, 3),
        137255: (3, 0, 64, 48, 24), 137353: (3, 0, 64, 48, 24),
        137490: (3, 0, 236, 48, 24), 137563: (3, 0, 288, 113, 24),
        137723: (3, 0, 288, 208, 13),
    }
    folder, replay, trace = scene(proof, "gods-stock-three", [*cd32(roms), "--cd", iso.with_suffix(".cue")],
                                  137723, 5000, gods_run_inputs(), 137490, [3758, 16250, *markers])
    check_cdxl(iso, folder, 3758, 318)
    check_gods_start(folder)
    for field, expected in markers.items():
        with frame_path(folder, field).with_suffix(".chipram").open("rb") as file:
            ram = file.read(0x226)
        observed = tuple(struct.unpack_from(">h", ram, a)[0] for a in (0x1d4, 0x224, 0x1e0, 0x1e2, 0x216))
        require(observed == expected, f"Gods field {field} expected {expected}, observed {observed}")
    check_death_audio(replay, trace, 137126, 137723)
    require(digest(iso) == GODS_ISO, "Original Gods media changed")
    print("Gods reached level three from cold boot. Lost one life at 137126 and moved again after respawn")


def check_cdxl_fetches(trace):
    # This player does not request BSCAN2. The Copper changes FMODE at
    # the top of the display, fetches six 64-bit units and adds 272 bytes.
    modes = [(event["Beam"]["Line"], event["Instruction"]["Second"]) for event in trace["Copper"]
             if event["WroteRegister"] and event["Instruction"]["First"] == 0x1fc]
    require(modes == [(0, 0), (43, 3)], f"Unexpected CDXL display mode {modes}")
    lines = plane_lines(trace)
    for plane in range(8):
        start = lines[82][plane][0]["Address"]
        for y in range(180):
            words = lines[82+y][plane]
            require(len(words) == 6 and all(t["Bits"] == 64 and t["Address"] == start + y*320 + 8*i
                                           for i, t in enumerate(words)),
                    f"Wrong CDXL fetch on plane {plane} row {y}")


def check_gods_start(folder):
    require(digest(frame_path(folder, 16250).with_suffix(".bmp")) ==
            "5ca05928514f600b5ec982bf59141226354b45ebe8945c0c11c642c1554b1382", "Level one picture changed")


def stock_gods(proof, roms, iso, fitted=False):
    require(digest(iso) == GODS_ISO, "Unexpected Gods disc edition")
    events = [pad(1)]
    for field in [11000, 11900, 12800, 13500, 14700, 15500, 16800, 18000]:
        events.extend((pad(field, 16, 64), pad(field + 12)))
    # The disc supplies these six ten-field pictures. Sample the same
    # source frames after accounting for the measured drive seek latency.
    samples = [(1758, 120), (3758, 318), (6758, 615), (8758, 813), (9758, 912), (10758, 1011)]
    args = [*cd32(roms), "--cd", iso.with_suffix(".cue")]
    if fitted:
        args.extend(["--fmv-rom", cartridge(roms), "--fmv-trace"])
    folder, replay, trace = scene(proof, "gods-cartridge" if fitted else "gods", args,
                                   19500, 250, events, 3758, [f for f, _ in samples])
    check_cdxl_fetches(trace)
    if fitted:
        accesses = [line.split()[2:] for line in replay.lines if line.startswith("FMV ")]
        require(accesses == [["W", "40000", "1000", "0"], ["R", "40000", "C800", "0"]],
                "Expected only the resident firmware probe on this CDXL disc")
    check_gods_start(folder)
    for field, n in samples:
        check_cdxl(iso, folder, field, n)
    require(sum(s[7] > 1000 for s in replay.series() if 1750 <= s[0] <= 10750) > 8000, "Silent opening")


def sleepwalker(proof, roms, media):
    options, inputs = sleepwalker_media(proof, roms, media)
    folder, replay, trace = scene(proof, "sleepwalker", options, 12500, 250, inputs, 7500)
    check_hud(folder, trace)
    require(replay.result["output"] == "0xAFBB41C4D4E98E17", "Sleepwalker changed from the control run")


def demo_options(name, kick13, adf):
    options = ["--rom", kick13, "--disk", adf]
    if name == "spooky-ecs":
        options.extend(["--agnus", "8375-318069-10", "--denise", "ecs",
                        "--chip-ram-kib", "1024", "--slow-ram-kib", "0"])
    return options


def spooky(proof, name, kick13, media):
    options = demo_options(name, kick13, spooky_media(proof, kick13, media))
    folder, replay, trace = scene(proof, name, options, 21000, 250, inspect=5000)
    check_spooky(name, folder, replay, trace)


def check_spooky(name, folder, replay, trace):
    lines = plane_lines(trace)
    registers_at_end = trace["Chipset"]["Registers"]
    require(registers_at_end[0x100 // 2] == 0x7a00 and registers_at_end[0x118 // 2:0x11c // 2] == [0x7777, 0xcccc],
            f"{name} lost the static BPL5DAT/BPL6DAT control latches")
    for field in (5000, 10250):
        require(registers(folder, field)["bplcon0"] == "7A00", f"Missing HAM transition at {field}")
    require(lines and all(max(channels) <= 3 for channels in lines.values()),
            "Unexpected fifth or sixth DMA channel in seven-plane HAM mode")
    require(sum(len(planes) == 4 for planes in lines.values()) >= 200, "Too few four-plane lines")
    expected = {
        "spooky-ocs": ("0xFD7B8177BB9005C3",
                       "b45d1139980ab3431eea61cf4cc22e9b6b382f94e312dfccd1f017164d5d2bd5",
                       "5748d595d6da12556b2b64286f4adcfb666ad8424292921c9630824c754ffc34",
                       "ad780a938aeb691f8f25ff14b8ea0fd76001e3bd6968b52cc183f66fbd3139df",
                       "965e36af2eab04003fe6af43213ea4ea7ece1fee2835487a31118620b5181e22"),
        "spooky-ecs": ("0x9248A6BCEBCC6A54",
                       "b57b655b4c85d5d4cb718768c67cb42fa50d2123e9621439b6b1af1c423cac3a",
                       "a88913aa1d9be99aa17f8f71fe992866666535314896561061feda0def544a9f",
                       "74be4d2f73cb86cac610fb26bc46110cd2ad87829d706be39e2934b089e4a04a",
                       "8989eb1b18889ff4a9a32c4a0d1b9edd834fc60f91d94cfe3ac123eff322ef8a")
    }
    output, *images = expected[name]
    for field, sha in zip([5000, 10250, 17750, 21000], images, strict=True):
        require(digest(frame_path(folder, field).with_suffix(".bmp")) == sha, f"Unexpected picture at {field}")
    require(replay.result["output"] == output, f"{name} output changed")
    print(f"{name} matched both HAM pictures and the ending")


def brian_disc(media, allow_zip=False):
    title = "Brian the Lion (Europe) (En,Fr,De,It) (Gameplay CD-ROM)"
    archive = media / "Games" / "CD32" / (title + ".zip")
    if allow_zip and archive.is_file():
        require(digest(archive) == "625f561cd0f3cf979c9ac8bfa245ef965d0c8562c9cd29ff3ba59be06446ffb6",
                "Unexpected Brian ZIP edition")
        return archive
    return checked_tracks(media, title, 29,
                         "7084344fe919d28a59ae9a0b571a36d67df43243627157a7268d75b635ff6f69")


def brian(proof, roms, media):
    cue = brian_disc(media)
    nvram = proof.directory / "brian.nvr"
    common = [*cd32(roms), "--cd", cue, "--nvram", nvram]
    # The binary calls StoreNV then SetNVProtection for each missing item.
    # Record first boot separately. All three are read back on the warm run.
    for index in range(2):
        folder, _, _ = scene(proof, f"brian-init-{index+1}", common, 1600, 400)
        require(nvram.stat().st_size == 1024, "Missing CD32 save memory")
        proof.directory.joinpath(f"brian-{index+1}.nvr").write_bytes(nvram.read_bytes())
        print(f"Brian init {index+1} {digest(nvram)}, slots {save_pointers(folder, 1600)}")
    controls = [pad(*event) for event in [
        (1,), (1420, 16, 64), (1432,), (2600, 16, 64), (2612,), (3800, 16, 64), (3812,),
        (4520, 16, 64), (4532,), (4800, 16, 64), (4812,), (5400, 32, 32), (5410,),
        (5790, 8), (6040,), (6500, 16, 64), (6512,), (7790, 4), (7808,), (7840, 8), (8030,),
        (8050, 24, 64), (8060, 8), (8180,), (8250, 4), (8340,), (8690, 8), (9000,)]]
    probes = [1600, 2808, 7196, 7750, 7800, 7850, 7900, 8150, 8300, 8350]
    # The first boot is playable without an existing save file. Select
    # Game 4 (No Save) with three distinct Down presses before Red.
    cold_nvram = proof.directory / "brian-cold.nvr"
    down = [pad(*event) for event in [(4050, 2), (4060,), (4160, 2), (4170,), (4270, 2), (4280,)]]
    cold_controls = sorted([*controls, *down], key=lambda item: item["Frame"])
    cold_slot = proof.directory / "brian-cold.cps"
    fresh, startup, first_trace = scene(proof, "brian-cold", [*common[:-1], cold_nvram, "--save-state", cold_slot],
                                        9250, 9250, cold_controls, 7900, [*probes, 4310])
    check_brian(fresh, startup, first_trace, cold=True)
    require(cold_nvram.read_bytes() == (proof.directory / "brian-1.nvr").read_bytes(),
            "No Save changed the guest's first-boot NVRAM")
    # The measured seek policy shifts the menu by +8 fields and the level
    # separator by -4. Retain the original picture digests at those phases.
    folder, replay, trace = scene(proof, "brian", common, 9250, 9250, controls, 7900,
                                  probes)
    check_brian(folder, replay, trace)
    for field in probes[1:]:
        require(digest(frame_path(fresh, field).with_suffix(".bmp")) ==
                digest(frame_path(folder, field).with_suffix(".bmp")), f"Cold and warm Brian differ at {field}")

    # An earlier dirty slot must never auto-publish over the newer file.
    latest = nvram.read_bytes()
    require(latest != cold_nvram.read_bytes(), "Expected distinct Brian save generations")
    exported = proof.directory / "brian-private.nvr"
    proof.run("brian-private", [*common, "--load-state", cold_slot, "--export-nvram", exported], 2)
    require(exported.read_bytes() == cold_nvram.read_bytes(), "Restored EEPROM bytes changed")
    require(nvram.read_bytes() == latest, "Restoring the old slot replaced newer EEPROM progress")
    print("Both Brian save generations survived the fresh-process restore")


def save_pointers(folder, field):
    with frame_path(folder, field).with_suffix(".chipram").open("rb") as file:
        file.seek(0x40)
        return struct.unpack(">3I", file.read(12))


def check_brian(folder, replay, trace, cold=False):
    pointers = save_pointers(folder, 1600)
    if cold:
        require(pointers == (0, 0, 0), f"First-boot save behavior changed, inspect the EEPROM trace {pointers}")
    else:
        require(all(0 < pointer < 0x200000 for pointer in pointers), f"Unreadable save entries {pointers}")
    require(sum(s[7] > 1000 for s in replay.series() if 7700 <= s[0] <= 9000) > 400, "No jungle audio")
    # Preserve the title with the animated background and the patterned
    # separator above the level announcement in addition to the live jungle.
    for field, sha in [(2808, "5b46edc35b476777adbdee02dbb4bd387ab4b2eaee58801c9ba4796141a535e8"),
                       (7196, "4f858d4cf09727053ebab33a6d07de6a1ea0bf28c34bfc522358733ad8926a24")]:
        require(digest(frame_path(folder, field).with_suffix(".bmp")) == sha, f"Unexpected Brian picture at {field}")
    require(any(t["Owner"] == "Blitter" for t in trace["Transfers"]), "Missing blitter activity")
    # Use the color of the player's shorts below the HUD. The left edge
    # tracks movement even when the sprite changes width or the camera pans.
    positions = {}
    for field in [7750, 7800, 7850, 7900, 8150, 8300, 8350]:
        image = Raster(frame_path(folder, field).with_suffix(".bmp"))
        marker = bytes.fromhex("ff7722")
        data = bytes(image.data)
        row = image.width * 4
        positions[field] = min((pos // 4 for line in range(70, 225)
                                if (pos := data[line*row:(line+1)*row].find(marker)) >= 0 and pos % 4 == 0),
                               default=-1)
        for y in range(image.height):
            samples = data[y*row:(y+1)*row]
            require(not any(samples[i] for start, end in
                            ([(0, 515), (1775, image.width)] if 44 <= y <= 249 else [(0, image.width)])
                            for i in range(start*4, end*4) if (i & 3) < 3),
                    f"Unexpected jungle border at field {field}, line {y}")
    require(positions == {7750: 672, 7800: 628, 7850: 572, 7900: 1128, 8150: 964, 8300: 976, 8350: 544},
            f"Wrong left, right or respawn positions {positions}")
    print(f"Brian jungle and respawn matched, marker x {positions}")

def cannon(proof, roms, media, name):
    fitted = name != "cannon-stock"
    natural = name == "cannon-fmv"
    cue = cannon_disc(media)
    args = [*cd32(roms), "--cd", cue, "--cd-trace"]
    if fitted:
        args.extend(["--fmv-rom", cartridge(roms), "--fmv-trace"])
    controls = [pad(1)]
    for f in [8600, 9420, 10320, 11000, 11800, 12350, 12750, 13300]:
        if natural and f == 8600:
            continue  # Let track 2 reach lead-out without a stop request.
        controls.extend([pad(f, 0, 64), pad(f + 12)])
    controls.extend(pad(*event) for event in [
        (17950, 0, 64), (17960,), (18100, 8), (18148,), (18158, 0, 64), (18168,),
        (18220, 2), (18240,), (18260, 0, 64), (18280,), (18320, 8), (18360,), (18400, 4), (18440,),
        (18950, 0, 64), (18965,), (19100, 0, 64), (19112,), (19200, 8), (19235,),
        (19300, 4), (19345,)])
    if natural:
        controls.extend(pad(*event) for event in [
            (19700, 0, 64), (19712,), (19900, 0, 64), (19912,), (20000, 8), (20050,),
            (20100, 4), (20150,), (20500, 0, 64), (20512,), (20710, 8), (20760,),
            (20800, 8), (20840,), (20900, 4), (20940,)])
    fields = 21100 if natural else 19600
    folder, replay, _ = scene(proof, name, args, fields, 100, controls,
                               extra_fields=(520, 8750, *range(8772, 8791)) if natural else (range(8601, 8620) if fitted else ()))
    check_cannon(folder, replay, fitted, natural)


def check_cannon(folder, replay, fitted, natural):
    rows = {int(line.split()[1]): line for line in replay.lines if line.startswith("CD ")}
    require(len(rows) == (21100 if natural else 19600), "Incomplete CD32 drive trace")
    log = [line.split() for line in replay.lines if line.startswith("FMV ")]
    events = [rec[2] for rec in log]
    title_field = 10000 if fitted else 1600
    require(digest(frame_path(folder, title_field).with_suffix(".bmp")) ==
            "7c942931b2d08a28264ef962003ab5331b299101504e54c37483ad1d7630d97c", "Wrong title screen")
    # This marker is the yellow pointer, also present in the left HUD.
    # Measure its rightmost sample in the playfield after both directions.
    start = 19200
    positions = []
    for field in range(start, start + 300, 100):
        picture = Raster(frame_path(folder, field).with_suffix(".bmp"))
        xs = [x for x in range(720, 1800) for y in range(65, 271) if picture.color(x, y) == 0xeecc00]
        require(xs, f"Missing pointer at field {field}")
        positions.append(max(xs))
    expected = [1143, 1563, 1023] if fitted and not natural else [1355, 1775, 1235]
    require(positions == expected, f"Unexpected response to right and left in mission 1 at {start}, got {positions}")
    print(f"Cannon Fodder mission pointer at {start}, {positions}")
    if not fitted:
        require(not events and not any(" FMV " in line for line in rows.values()), "Cartridge appeared on stock CD32")
        return
    require(all(" Playing " in rows[f] for f in (750, 2500, 5000, 8000, 8400)), "Movie did not play through")
    if natural:
        # The guest resets the board on reaching lead-out. Five pictures are
        # still queued at that instant. An independent decode checks all 4142.
        require(" LBA 39909 " in rows[8772] and " Playing " in rows[8772], "Missed track end")
        require(" Stopped " in rows[8773] and " LBA 25655 " in rows[8791],
                "Did not return to track 1 after the failed read at lead-out")
    else:
        require(" LBA 39651 " in rows[8600] and " Stopped " in rows[8601] and " LBA 25655 " in rows[8621],
                "Did not honor the stop request and return to track 1")
    # CL450 Reset() blanks the display to the current border. The
    # driver sets $111111 before the first picture and retains the
    # keyer for 17 or 19 fields at the end of playback.
    first, release = (8773, 8790) if natural else (8601, 8620)
    border = bytes.fromhex("111111ff") * (704 * 2)
    for field in [500, *range(first, release)]:
        if field >= first:
            require("control 7000 Stopped" in rows[field], f"Overlay released early in {field}")
        image = Raster(frame_path(folder, field).with_suffix(".bmp"))
        for line in range(25, 313):
            offset = (image.width * line + 400) * 4
            require(image.data[offset:offset+len(border)] == border,
                    f"Incorrect border at field {field}, line {line}")
    require("control 3000 Stopped" in rows[release], "Overlay remained enabled")
    require(" Stopped " in rows[start], "Movie did not release control")
    count = 4137 if natural else 4051
    require(events.count("PIC") == count and all(k in events for k in ("VIDEO", "AUDIO", "CMD", "IRQ")),
            "Missing cartridge traffic or pictures")
    require(not set(events).intersection({"BAD", "HOLD", "DROP"}), "Unexpected decoder error or timing change")
    ends = [(int(r[4], 16), int(r[5], 16)) for r in log if r[2] == "END"]
    require(ends == [(1963, 11583820), (3518, 20762516)], f"Unexpected sequence boundaries {ends}")
    for n, r in enumerate((r for r in log if r[2] == "PIC"), 1):
        expected = 0xffffffffffffffff if n <= 18 else (n - 1) * 3600
        require(int(r[4], 16) == n and int(r[5], 16) == expected, f"Wrong PTS for picture {n}")
    require(sum(s[7] > 1000 for s in replay.series() if 750 < s[0] < 8400) > 6900, "Movie audio is absent")
    print(f"Cannon Fodder played {count} pictures with sound and returned to the game")


def startup(proof, roms, media, kick13, iso):
    """Stop at a recognizable title or opening picture on each machine."""
    def boot(name, args, field, picture, inputs=()):
        folder, _, _ = scene(proof, "start-" + name, args, field, field,
                             [e for e in inputs if e["Frame"] <= field])
        frame = frame_path(folder, field).with_suffix(".bmp")
        require(digest(frame) == picture, f"Unexpected {name} startup picture at {field}. See {frame}")
        print(f"{name} startup picture matched at field {field}")

    options, events = sleepwalker_media(proof, roms, media)
    boot("sleepwalker", options, 4500, "ed67dc9b7be80e7b33abf610ead5f6a579c749e0046003f5e44a6a4303599e28", events)
    adf = spooky_media(proof, kick13, media)
    for name, picture in [("spooky-ocs", "b7380734a029cb9b6dd6379fb9314edd3acf543d4eae7c4a4556136d0d576c92"),
                          ("spooky-ecs", "26c98e8effa38c07f54136ec12ce42cd9e68741c219dc4fb1e05c03c4c3e07ee")]:
        boot(name, demo_options(name, kick13, adf), 1250, picture)
    boot("brian", [*cd32(roms), "--cd", brian_disc(media, allow_zip=True), "--nvram", proof.directory / "start-brian.nvr"],
         2808, "5b46edc35b476777adbdee02dbb4bd387ab4b2eaee58801c9ba4796141a535e8",
         [pad(1), pad(1420, 16, 64), pad(1432), pad(2600, 16, 64), pad(2612)])
    require(digest(iso) == GODS_ISO, "Unexpected Gods disc edition")
    boot("gods", [*cd32(roms), "--cd", iso.with_suffix(".cue")], 1758,
         "11c110922a3d48349f4fa2860d34ba02b03b7c266fd90f2b77386e13ac00dec9", [pad(1)])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--runner", type=Path, required=True)
    parser.add_argument("--directory", type=Path, required=True, help="New folder for logs, states and local probes")
    parser.add_argument("--media", type=Path, default=Path(r"D:\DATA\Images"))
    parser.add_argument("--roms", type=Path, required=True, help="Directory with the specified firmware revisions")
    parser.add_argument("--kick13", type=Path, help="Kickstart 1.3 image for Spooky Town")
    parser.add_argument("scenes", nargs="+", choices=["startup", "gods", "gods-cartridge", "gods-level-three", "gods-stock-three",
                                                     "sleepwalker", "spooky-ocs", "spooky-ecs", "brian",
                                                     "cannon-fmv", "cannon-stop", "cannon-stock"])
    opt = parser.parse_args()
    proof = NativeProof(opt.runner, opt.directory)
    media = opt.media.resolve()
    roms = Firmware(opt.roms.resolve(), proof.runner)
    name = "Gods (2015-12-31)(Renegade)[f www.cd32.co.uk]"
    iso = media / "Games" / "CD32" / name / (name + ".iso")
    for test in opt.scenes:
        if test == "startup":
            startup(proof, roms, media, (opt.kick13 or roms.directory / "Kickstart_13.rom").resolve(), iso)
        elif test in ("gods", "gods-cartridge"):
            stock_gods(proof, roms, iso, test == "gods-cartridge")
        elif test == "gods-stock-three":
            stock_level_three(proof, roms, iso)
        elif test == "gods-level-three":
            level_three(proof, roms, iso)
        elif test.startswith("cannon-"):
            cannon(proof, roms, media, test)
        elif test == "brian":
            brian(proof, roms, media)
        elif test == "sleepwalker":
            sleepwalker(proof, roms, media)
        elif test.startswith("spooky-"):
            spooky(proof, test, (opt.kick13 or roms.directory / "Kickstart_13.rom").resolve(), media)


if __name__ == "__main__":
    main()
