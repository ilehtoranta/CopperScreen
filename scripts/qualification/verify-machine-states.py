"""Verify CopperScreen states and native disk writes. Use only a new local scratch directory."""
import argparse
import hashlib
from pathlib import Path
import shutil
import struct
import subprocess
import sys

from native_proof import NativeProof, Replay, digest, require
from qualification_media import Firmware, cartridge, cannon_disc, cd32, checked_tracks, sleepwalker_media, spooky_media


def flatten(image, output):
    # Independently validate the CSDISK01 stream, applying *all* changes in
    # order to a disposable copy for a stock Amiga filesystem reader.
    base = bytearray(image.read_bytes())
    sectors = len(base) // 512
    data = Path(str(image) + ".copper-delta").read_bytes()
    require(data[:48] == b"CSDISK01" + struct.pack("<Q", sectors) + hashlib.sha256(base).digest(), "Wrong IDE base")
    require(len(data) > 48 and (len(data)-48) % 552 == 0, "Invalid IDE sector journal length")
    modified = set()
    for pos in range(48, len(data), 552):
        payload = data[pos:pos+520]
        sector, = struct.unpack_from("<Q", payload)
        require(sector < sectors and hashlib.sha256(payload).digest() == data[pos+520:pos+552], "Bad IDE sector")
        modified.add(sector)
        base[512*sector:512*(sector+1)] = payload[8:]
    with output.open("xb") as file:
        file.write(base)
    print(f"Flattened {len(modified)} distinct changed sectors")


def a600(roms):
    return ["--rom", roms.checked("amiga-os-205.rom",
                                 "8d57d6e9d976df42d91ff9d10a5eedaede1a00e3b4b34cad750ca5ff7229f28a"),
            "--a600"]


def ide(proof, roms):
    prepare = [sys.executable, Path(__file__).with_name("prepare-a600-ide.py")]
    first = proof.directory / "live"
    other = proof.directory / "fork"
    exported = proof.directory / "verification"
    subprocess.run([*prepare, "--create", first], check=True)
    live = first / "boot.hdf"
    fork = other / "boot.hdf"
    base = digest(live)

    def options(path):
        return [*a600(roms), "--ide-writable", path, "--ata-trace", "--signal-probe"]

    # Freeze the initial disk before either side writes. The two replays
    # must start from the very same RDB, timestamps and volume identity.
    proof.run("a600hd-base", options(live), 1, ["--save-state", proof.directory / "base.cps"])
    shutil.copytree(first, other)
    known = proof.directory / "live.cps"
    split = proof.directory / "mid-write.cps"
    actual = proof.directory / "resumed.cps"
    before = proof.run("a600hd-live", options(live), 364, ["--warmup", "236", "--save-state", known])
    cut = proof.run("a600hd-split", options(fork), 236, ["--save-state", split])
    tail = [line for line in cut.lines if line.startswith("ATA ")]
    require(any(" W1 DA201C C5" in line for line in tail)
            and " W1 DA201C 30" in next(line for line in reversed(tail) if " W1 DA201C " in line)
            and " R1 DA201C 58" in tail[-1], "Did not see DRQ for ATA WRITE SECTORS")
    stop = next(line for line in cut.lines if line.startswith("ATA_STOP "))
    require(stop.startswith(f"ATA_STOP {cut.result['cycle']} command=30 status=80 pio=0/512 buffered=512 ")
            and int(stop.split("next=")[1]) > int(cut.result["cycle"]),
            "Did not split during the buffered write before media completion")
    journal = Path(str(fork) + ".copper-delta")
    saved_head = digest(journal)
    resumed = proof.run("a600hd-restore", options(fork), 364, ["--load-state", split, "--save-state", actual])
    before.identical(resumed)
    require(digest(known) == digest(actual) and digest(journal) == saved_head,
            "Restored IDE state diverged or modified the later disk head")
    require(digest(fork) == base == digest(live), "IDE base changed")
    print(f"IDE write at {cut.result['cycle']} resumed through 600, final SHA-256 {digest(actual)}")
    proof.run("a600hd-reboot", options(live), 750)
    require(digest(live) == base, "Reboot modified the base")
    exported.mkdir()
    flatten(live, exported / "boot.hdf")
    subprocess.run([*prepare, "--verify", exported], check=True)


def plus(roms):
    return ["--rom", roms.checked("amiga-os-204.rom",
                                 "d0b70e8a1772614b897f92c33cb299bed3fc8e3de488fc12f67f97fc2486eb79"),
            "--agnus", "8375-318069-10", "--denise", "ecs", "--chip-ram-kib", "1024", "--slow-ram-kib", "0"]


def aga(roms):
    return ["--rom", roms.checked("amiga-os-310-a1200.rom",
                                 "6d43840d4099a74170ea0f0425b6257c3891ebcaa39c4d1840075a9ab22b5707"),
            "--agnus", "alice", "--denise", "lisa", "--chip-ram-kib", "2048", "--slow-ram-kib", "0"]


def cores(proof, roms):
    # Exercise each interpreter and both clock paths of the 68040 JIT.
    # This proves continuity through firmware execution, not compatibility
    # of unpatched Kickstart with every CPU or accelerator product.
    for model in ["68000", "68010", "68ec020", "68020", "68030", "68040", "68060"]:
        board = plus(roms) if model in ("68000", "68010") else aga(roms)
        proof.resume(model, [*board, "--cpu", model, "--fast-ram-kib", "2048"], 181, 24)
    for multiplier in [1, 4]:
        name = f"68040-jit-{multiplier}"
        options = [*aga(roms), "--cpu", "68040", "--jit", "--cpu-clock-multiplier", str(multiplier),
                   "--fast-ram-kib", "2048"]
        proof.resume(name + "-hot", options, 1, 6)
        proof.resume(name, options, 181, 24)


def floppy_exports(proof, kick13, adf):
    # Work with copies. Neither a restored branch nor an interrupted validation
    # should ever publish over an existing disk or another output.
    source = digest(adf)
    later = proof.directory / "level-three.adf"
    level_three = bytearray(adf.read_bytes())
    level_three[732] ^= 1
    with later.open("xb") as file:
        file.write(level_three)
    saved = proof.directory / "level-two.cps"
    options = ["--rom", kick13, "--disk", adf, "--writable-drive", "0"]
    proof.run("floppy-export-base", options, 12, ["--save-state", saved])
    before = digest(saved)
    private = proof.directory / "copy.adf"

    def refused(name, arguments, reason):
        log = proof.directory / (name + ".log")
        with log.open("xb") as target:
            result = subprocess.run(["dotnet", proof.runner, *options, "--frames", "1", *arguments],
                                    cwd=proof.directory, stdout=target, stderr=subprocess.STDOUT,
                                    stdin=subprocess.DEVNULL, check=False)
        require(result.returncode == 2 and reason in log.read_text(encoding="utf-8-sig"), f"Check rejection in {log}")

    refused("floppy-newer", ["--load-state", saved, "--export-adf", "0", later],
            "Restored floppy exports require new files")
    refused("floppy-collision", ["--save-state", private, "--export-adf", "0", private],
            "separate output files")
    require(not private.exists(), "A rejected export left a partial file")
    corrupt = proof.directory / "corrupt.cps"
    with corrupt.open("xb") as file:
        file.write(saved.read_bytes()[:-1])
    refused("floppy-corrupt", ["--load-state", corrupt, "--save-state", private], "checksum mismatch")
    proof.run("floppy-private", options, 1, ["--load-state", saved, "--export-adf", "0", private])
    require(digest(adf) == source == digest(private) and digest(saved) == before and later.read_bytes() == level_three,
            "The original disk, slot, later disk or private copy changed")
    print("Private floppy export and three rejection cases passed")


def native(proof, roms, kick13, media):
    adf = spooky_media(proof, kick13, media)
    floppy_exports(proof, kick13, adf)
    disk = ["--disk", adf]
    proof.resume("a500", ["--rom", kick13, *disk], 391, 32)
    proof.resume("a500plus", [*plus(roms), *disk], 847, 21)
    proof.resume("a600", [*a600(roms), *disk], 1204, 23)
    brian = checked_tracks(media, "Brian the Lion (Europe) (En,Fr,De,It) (Gameplay CD-ROM)", 29,
                           "7084344fe919d28a59ae9a0b571a36d67df43243627157a7268d75b635ff6f69")
    for mode in ["pal", "ntsc"]:
        proof.resume("cd32-" + mode, [*cd32(roms), "--video-standard", mode, "--cd", brian, "--cd-trace"], 1044, 72)
    name = "Gods (2015-12-31)(Renegade)[f www.cd32.co.uk]"
    iso = media / "Games" / "CD32" / name / (name + ".iso")
    require(digest(iso) == "3d20151840bb8668e8c29e62002cc0ef9defa7646472931c5aab95bdfe73649a", "Wrong Gods release")
    proof.resume("cd32-cdxl", [*cd32(roms), "--cd", iso.with_suffix(".cue"), "--cd-trace"], 1723, 61)
    drives, inputs = sleepwalker_media(proof, roms, media)
    proof.resume("a1200", [*drives, "--input-script", proof.script("sleepwalker", inputs)], 7481, 54)


def fmv_game(proof, roms, media):
    # The disc has two sequence transitions before the return to track 1.
    # Split six pictures before the first one, while picture and sound
    # packets are in flight. Compare the entire tail in a fresh process.
    controls = proof.script("fmv-game-input", [{"Frame": 1, "JoystickPort1": 0, "Cd32ButtonsPort1": 0}])
    args = [*cd32(roms), "--cd", cannon_disc(media), "--fmv-rom", cartridge(roms),
            "--input-script", controls, "--cd-trace", "--fmv-trace"]
    proof.resume("fmv-game", args, 4420, 4400)
    check_fmv_resume(proof.directory)


def check_fmv_resume(directory):
    saved = Replay(directory / "fmv-game-save.log")
    before = next(line for line in saved.lines if line.startswith("CD 4420 "))
    require(" Playing " in before and " picture 1957 " in before, "Did not save during MPEG playback")
    replay = Replay(directory / "fmv-game-resumed.log")
    rows = {int(l.split()[1]): l for l in replay.lines if l.startswith("CD ")}
    require(" Playing " in rows[4421] and " picture 1958 " in rows[4421], "Did not resume during MPEG playback")
    ends = [int(l.split()[4], 16) for l in replay.lines if l.startswith("FMV ") and " END " in l]
    require(ends == [1963, 3518], "Lost a sequence transition")
    require(" picture 4137 " in rows[8772] and " Stopped " in rows[8773] and " LBA 25655 " in rows[8791],
            "Did not finish playback and return to track 1")
    require(sum(s[7] > 1000 for s in replay.series() if s[0] < 8400) > 3500, "Silent movie after resume")
    print("Cannon Fodder resumed before both sequence transitions and returned to track 1")


def cd_audio(proof, roms, media):
    # The 2018 CD-DA conversion uses a data ISO and ten separate MP3s.
    # Retain the ZIP to exercise archive staging, cue selection and reopening.
    archive = media / "Games/CD32/Gods (2018)(JOTD)[CD audio].zip"
    require(digest(archive) == "ed7d6b3319922b905ae2e245d2f0a386994dcc8b99f28ba45d8bebb9c6cd3e4f",
            "Wrong music edition of Gods")
    controls = [dict(Frame=1, JoystickPort1=0, Cd32ButtonsPort1=0)]
    for field in [1700, 2200, 3200, 4100, 4700, 5200, 5890, 6600, 7200]:
        controls.extend([dict(Frame=field, JoystickPort1=16, Cd32ButtonsPort1=64),
                         dict(Frame=field+12, JoystickPort1=0, Cd32ButtonsPort1=0)])
    script = proof.script("cd-audio-input", controls)
    for name, split, fields, lba in [("menu", 2950, 50, 96034), ("level", 4450, 80, 31940)]:
        track = "cd32-mp3-" + name
        disc = str(archive) + ("#/data.cue" if name == "level" else "")
        proof.resume(track, [*cd32(roms), "--cd", disc, "--input-script", script, "--cd-trace"], split, fields)
        replay = Replay(proof.directory / f"{track}-resumed.log")
        drive = [line for line in replay.lines if line.startswith("CD ")]
        require(len(drive) == fields and all("CDDA play " in line for line in drive) and
                int(drive[0].split()[-1]) == lba, f"The expected CD track did not play during {name}")
        require(sum(row[7] > 100 for row in replay.series()) > fields // 2, f"Silent CD audio during {name}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--runner", type=Path, required=True)
    parser.add_argument("--directory", type=Path, required=True)
    parser.add_argument("--media", type=Path, default=Path(r"D:\DATA\Images"))
    parser.add_argument("--roms", type=Path, required=True)
    parser.add_argument("--kick13", type=Path)
    parser.add_argument("suites", nargs="+", choices=["ide", "cores", "native", "cd-audio", "fmv-game"])
    opt = parser.parse_args()
    proof = NativeProof(opt.runner, opt.directory)
    media = opt.media.resolve()
    roms = Firmware(opt.roms.resolve(), proof.runner)
    kick13 = (opt.kick13 or roms.directory / "Kickstart_13.rom").resolve()
    for suite in opt.suites:
        if suite == "ide":
            ide(proof, roms)
        elif suite == "cores":
            cores(proof, roms)
        elif suite == "native":
            native(proof, roms, kick13, media)
        elif suite == "fmv-game":
            fmv_game(proof, roms, media)
        elif suite == "cd-audio":
            cd_audio(proof, roms, media)


if __name__ == "__main__":
    main()
