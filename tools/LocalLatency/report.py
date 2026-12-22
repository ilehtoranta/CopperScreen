"""Correlate the single outstanding transition with native and desktop markers."""
import csv
import json
from statistics import median
from math import ceil


def summarize(folder):
    def read(name):
        with (folder/(name+'.csv')).open(newline='') as f:
            return list(csv.reader(f))
    events = read('events')
    samples = [(int(t),int(field),mouse=='True',fire=='True') for t,field,mouse,fire in read('samples')]
    trace = [(int(t),kind,int(frame),int(bits),int(audio))
             for t,kind,frame,bits,audio in read('trace')[1:]]
    if not events or not samples or not trace:
        raise ValueError('Missing measurement')
    if any(r[1]=='overflow' for r in trace):
        raise ValueError('Trace overflow')
    rows = []
    for i,(start,name,level) in enumerate(events):
        start = int(start)
        end = int(events[i+1][0]) if i+1<len(events) else samples[-1][0]
        down = level=='True'
        mouse = name=='mouse'
        channel = 2 if mouse else 3
        window = [s for s in samples if start<=s[0]<end]
        before = [s for s in samples if s[0]<start]
        if not before or before[-1][channel]==down or not window or window[-1][channel]!=down:
            raise ValueError(f'Unmatched input {i} {name} {level}')
        seen = next(s for s in window if s[channel]==down)
        records = [r for r in trace if start<=r[0]<end]
        def find(kind, earliest, frame=None):
            return next((t for t,k,f,_,_ in records if k==kind and t>=earliest
                         and (frame is None or f==frame)),None)
        received = find('mouse' if mouse else 'key',start)
        applied = find('apply',received) if received else None
        fields = [r for r in records if r[1]=='field' and r[0]>=(applied or end)
                  and bool(r[3] & (1<<(11 if mouse else 12)))==down]
        if not fields:
            raise ValueError(f'Missing guest response {i} {name} {level}')
        guest,_,_,_,audio = fields[0]
        visible = next((r for r in fields if (r[3]>>2)&255==seen[1]),None)
        if not visible:
            raise ValueError('Unmatched desktop counter')
        frame = visible[2]
        published = find('publish',applied,frame)
        presented = find('present',published,frame) if published else None
        if not presented or presented>seen[0]:
            raise ValueError('Unmatched presentation')
        times = [received,applied,guest,published,presented,seen[0]]
        rows.append(dict(input=name,down=down,field=frame,queued=audio,
                         **dict(zip(['receive','apply','guest','publish','present','desktop'],
                                    [round((v-start)/1e6,3) for v in times]))))
    changes = [(b[1]-a[1])%256 for a,b in zip(samples,samples[1:])]
    if any(d>10 for d in changes):
        raise ValueError('Counter discontinuity')
    result = dict(startup_missing_samples=sum(f for t,k,f,_,_ in trace
                                              if t<samples[0][0] and k=='missing'),
                  missing_fields=sum(max(0,d-1) for d in changes),
                  max_capture_gap_ms=max(b[0]-a[0] for a,b in zip(samples,samples[1:]))/1e6,
                  missing_samples=sum(f for t,k,f,_,_ in trace
                                      if samples[0][0]<=t<=samples[-1][0] and k=='missing'))
    updates = [a[0] for a,d in zip(samples[1:],changes) if d]
    intervals = sorted((b-a)/1e6 for a,b in zip(updates,updates[1:]))
    if intervals:
        result['desktop_interval_ms'] = dict(median=median(intervals),
            p95=intervals[ceil(.95*len(intervals))-1], worst=max(intervals))
    for name in sorted(set(r['input'] for r in rows)):
        group = [r for r in rows if r['input']==name and r['down']]
        values = sorted(r['desktop'] for r in group)
        result[name] = dict(count=len(values),median=median(values),p95=values[ceil(.95*len(values))-1],
                            p99=values[ceil(.99*len(values))-1],worst=max(values),
                            guest=median(r['guest'] for r in group))
    (folder/'stages.json').write_text(json.dumps(rows,indent=2))
    (folder/'result.json').write_text(json.dumps(result,indent=2))
    return result
