"""Identify the exact local media used in the native regression and resume tests."""
from dataclasses import dataclass
import hashlib
import json
from pathlib import Path
import subprocess
import zipfile

from native_proof import digest, require


def verify_rom(runner, path, sha):
    # The runner reads the same licensed key as the desktop. It returns
    # only a digest, so a replay directory never needs a decoded ROM copy.
    with path.open("rb") as source:
        encoded = source.read(11) == b"AMIROMTYPE1"
    if encoded:
        result = subprocess.run(["dotnet", runner, "--rom-sha256", path], capture_output=True,
                                text=True, encoding="utf-8", errors="replace", timeout=30)
        require(result.returncode == 0, f"Could not read {path.name}. {result.stderr.strip()}")
        actual = result.stdout.strip()
    else:
        actual = digest(path)
    require(actual == sha, f"Wrong ROM revision for {path.name}. Check the image and any matching rom.key.")
    return path


@dataclass(frozen=True)
class Firmware:
    directory: Path
    runner: Path

    def checked(self, name, sha):
        return verify_rom(self.runner, self.directory / name, sha)


def cd32(roms):
    return ["--cd32", "--rom",
            roms.checked("amiga-os-310-cd32.rom", "3586355514947b5ab48c8755dc004fab94f188b19e7bce491c8f9693499e830b"),
            "--extended-rom",
            roms.checked("amiga-ext-310-cd32.rom", "d964826432559994ffe329f643fd4e42dbbff313362d9434945725d7119cae87")]


def cartridge(roms):
    return roms.checked("amiga-ext-310-cd32-fmv.rom",
                       "680e654880c891a3b03e6107ed30b10903efca16c1dac1b4c8e7835f4e37acb6")


def cannon_disc(media):
    return checked_tracks(media, "Cannon Fodder (Europe)", 2,
                          "b77d783be74a52afaa7170615d7fd065a8a0db41f113a89cc62b15ce05ab2bbc")


def checked_floppy(archive, sha, directory):
    path = directory / (archive.stem + ".adf")
    with zipfile.ZipFile(archive) as source:
        entries = [item for item in source.infolist() if item.filename.lower().endswith(".adf")]
        require(len(entries) == 1 and entries[0].file_size == 901120, f"Expected a single DD floppy in {archive}")
        contents = source.read(entries[0])
    require(hashlib.sha256(contents).hexdigest() == sha, f"Wrong floppy in {archive}")
    if not path.exists():
        with path.open("xb") as file:
            file.write(contents)
    require(digest(path) == sha, f"Wrong working copy of {archive}")
    return path


def sleepwalker_media(proof, roms, media):
    options = ["--rom", roms.checked("amiga-os-310-a1200.rom",
                                     "6d43840d4099a74170ea0f0425b6257c3891ebcaa39c4d1840075a9ab22b5707"),
               "--agnus", "alice", "--denise", "lisa", "--cpu", "68ec020",
               "--chip-ram-kib", "2048", "--slow-ram-kib", "0", "--drives", "4"]
    for index, sha in enumerate([
        "2d04523d2d47e3a9cec51ed14be0b6354749512d89cf842fdb6170e197bee549",
        "3ae6a1d35b499a9188681a135dfdba5cc357623308c75b5c83949e17aafbe0b3",
        "4a8cc01b66881ac22b6eb025dbb01f16366d3dc211179e729932eab18b156f24",
        "66715bd4ebfaa27de369a2f10c6e0d258ebcdd570f3c0df0ad640ecf331a04f4",
    ]):
        tag = "[cr FLT]" if index == 0 else ""
        name = f"Sleepwalker (1993)(Ocean)(AGA)(Disk {index+1} of 4){tag}[Comic Relief].zip"
        adf = checked_floppy(media / "Games" / "AGA" / name, sha, proof.directory)
        options.extend(["--disk" if index == 0 else f"--disk{index}", adf])
    inputs = []
    for field in [2700, 3400, 4000, *range(4520, 12021, 500)]:
        inputs.extend((dict(Frame=field, JoystickPort1=16), dict(Frame=field+14, JoystickPort1=0)))
    return options, inputs


def spooky_media(proof, kick13, media):
    verify_rom(proof.runner, kick13, "ee05862d8102a08436ac4056da7d549db31625c7d47b24dfb7b3c9a5c113ca53")
    adf = checked_floppy(media / "Demos/OCS/amiga_demo_ghostown_spooky_town_fixed.zip",
                         "df13516d7e994d8d8c5cfb3a3c8c054be40874cfbb4eaff8634ba48d34f65e6a", proof.directory)
    return adf


def checked_tracks(media, title, count, checksum):
    base = media / "Games" / "CD32" / title
    cue = base / (title + ".cue")
    manifest = json.loads(Path(__file__).with_name("cd32-tracks.json").read_text(encoding="utf-8"))
    require(digest(cue) == checksum, "CUE layout or edition differs")
    expected = manifest[title]
    require(len(expected) == count, "Wrong track count")
    for filename, sha in expected.items():
        require(Path(filename).name == filename and digest(base / filename) == sha, f"Wrong track {filename}")
    return cue
