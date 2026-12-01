"""Build a fresh CopperOS candidate HDF with the native Copperzoid application."""

import argparse
import hashlib
import importlib.util
import json
from pathlib import Path


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--copperos-root', type=Path, required=True)
    parser.add_argument('--desktop-directory', type=Path, required=True)
    parser.add_argument('--copperzoid-directory', type=Path, required=True)
    parser.add_argument('--output-directory', type=Path, required=True)
    args = parser.parse_args()

    manifest = json.loads((args.desktop_directory / 'desktop.json').read_text(encoding='utf-8-sig'))
    builder = args.copperos_root / 'tools/ImageBuilder/build_system_image.py'
    spec = importlib.util.spec_from_file_location('copperos_ffs_producer', builder)
    producer = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(producer)
    disk = producer.Disk(16384)
    directories = {name: disk.directory(disk.root, name) for name in ('C', 'L', 'S', 'Games')}
    game_directory = disk.directory(directories['Games'], 'Copperzoid')

    for path, digest_key, size_key in (
            ('C/Desktop', 'commandSha256', 'commandBytes'),
            ('L/CopperHome', 'sha256', 'imageBytes'),
            ('L/CopperGUI', 'providerSha256', 'providerBytes')):
        data = (args.desktop_directory / path).read_bytes()
        if not data.startswith(b'\x00\x00\x03\xf3') or len(data) != manifest[size_key] or sha256(data) != manifest[digest_key].lower():
            raise ValueError(f'The desktop manifest does not match {path}')
        disk.file(directories[path[0]], path, data)

    for name in ('Copperzoid', 'Scenery', 'Workshop', 'Score.A', 'Score.B'):
        data = (args.copperzoid_directory / name).read_bytes()
        if not data or (name.startswith('Score.') and data != bytes(92)):
            raise ValueError(f'Invalid fresh Copperzoid input: {name}')
        disk.file(game_directory, 'Games/Copperzoid/' + name, data)
    disk.file(directories['S'], 'S/Startup-Sequence', b'C:Desktop\n')

    image = disk.finish()
    verification = producer.verify(image, disk.files)
    receipt = {
        'runtimeQualified': False,
        'bytes': len(image),
        'sha256': sha256(image),
        'geometry': 'DH0:2:32:0:255',
        'resetRomSha256': manifest['requiredRomSha256'],
        'files': disk.files,
        'verification': verification,
    }
    args.output_directory.mkdir(parents=True, exist_ok=False)
    (args.output_directory / 'CopperOS.hdf').write_bytes(image)
    (args.output_directory / 'desktop-image.json').write_text(json.dumps(receipt, indent=2) + '\n', encoding='utf-8')
    print('Created Copperzoid desktop candidate HDF: ' + receipt['sha256'])


if __name__ == '__main__':
    main()
