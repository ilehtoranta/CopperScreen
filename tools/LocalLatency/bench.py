"""Paired Windows desktop trials. Run on an idle, unlocked foreground desktop."""
import argparse
import json
from pathlib import Path
import subprocess
import sys
from compare import compare


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--out', type=Path, required=True)
    parser.add_argument('--exe', required=True)
    parser.add_argument('--rom', required=True)
    parser.add_argument('--cpus', help='Compare control, one and three workers on these four CPUs')
    parser.add_argument('--quick', action='store_true')
    args = parser.parse_args()
    args.out.mkdir(parents=True)
    results = {}
    arms = [('standard','off'), ('low','off')] if not args.cpus else [
        ('low', p) for p in ('control','one','three')]
    for repetition in range(1 if args.quick else 3):
        for standard in ('pal','ntsc'):
            for mode, prediction in arms:
                key = f'{standard}-{repetition}-{mode}-{prediction}'
                folder = args.out/key
                command = [sys.executable, str(Path(__file__).with_name('run.py')),
                           '--exe', args.exe, '--rom', args.rom, '--out', str(folder),
                           '--standard', standard, '--mode', mode, '--prediction', prediction,
                           '--count', '6' if args.quick else '150',
                           '--seconds', '13' if args.quick else '300']
                if args.cpus:
                    command.extend(['--cpus',args.cpus])
                subprocess.run(command, check=True)
                results[key] = json.loads((folder/'result.json').read_text())
                (args.out/'summary.json').write_text(json.dumps(results,indent=2))
        arms = arms[1:] + arms[:1]
    (args.out/'deltas.json').write_text(json.dumps(dict(compare(results)),indent=2))
    if any(row['missing_samples'] or row['startup_missing_samples'] for row in results.values()):
        raise SystemExit('Audio starvation observed. Review individual traces.')


if __name__ == '__main__':
    main()
