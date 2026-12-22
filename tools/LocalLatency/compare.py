"""Paired desktop comparisons. Negative deltas mean lower input latency."""
from pathlib import Path
import json
import sys


def compare(results):
    for key, candidate in results.items():
        standard, repeat, mode, workers = key.split('-')
        if mode != 'low' or workers == 'control':
            continue
        baseline = results[f'{standard}-{repeat}-' +
                           ('standard-off' if workers == 'off' else 'low-control')]
        pair = (baseline, candidate)
        reasons = []
        if any(r['startup_missing_samples'] or r['missing_samples'] for r in pair):
            reasons.append('audio starvation')
        if any(r[name]['count'] != baseline['mouse']['count']
               for name in ('keyboard','mouse','adapter') for r in pair):
            reasons.append('unequal sample counts')
        if reasons:
            yield key, {'invalid': reasons}
            continue
        deltas = {name: {metric: round(candidate[name][metric]-baseline[name][metric],3)
                         for metric in ('median','p95','p99','worst')}
                  for name in ('keyboard','mouse','adapter')}
        deltas['missing_fields'] = candidate['missing_fields']-baseline['missing_fields']
        deltas['max_capture_gap_ms'] = max(r['max_capture_gap_ms'] for r in pair)
        yield key, deltas


if __name__ == '__main__':
    print(json.dumps(dict(compare(json.loads(Path(sys.argv[1]).read_text()))),indent=2))
