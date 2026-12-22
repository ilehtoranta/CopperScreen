"""Windows desktop measurement. Only a narrow column of signal bits is retained."""
import argparse
import ctypes as c
from ctypes.wintypes import RECT, DWORD, POINT
import csv
import json
import os
from pathlib import Path
import subprocess
import time

import psutil
import mss
import numpy as np
from measure import WIDTH, locate, read_bands
import signal_disk

user = c.WinDLL("user32")
user.SetProcessDPIAware()
user.GetForegroundWindow.restype = c.c_void_p
user.WindowFromPoint.restype = c.c_void_p
user.GetAncestor.restype = c.c_void_p
clock = time.perf_counter_ns


def focused(pid):
    hwnd = user.GetForegroundWindow()
    owner = DWORD()
    user.GetWindowThreadProcessId(c.c_void_p(hwnd), c.byref(owner))
    return hwnd if owner.value == pid else None


def capture(child, out, count, seconds):
    end = clock() + 60_000_000_000
    with mss.MSS() as screen:
        while clock() < end:
            if child.poll() is not None:
                raise RuntimeError(f"Desktop exited {child.returncode}")
            hwnd = focused(child.pid)
            if hwnd:
                rect = RECT()
                user.GetWindowRect(c.c_void_p(hwnd), c.byref(rect))
                x = rect.left + int((rect.right - rect.left)*.35)
                box = (x-WIDTH//2, rect.top, x+WIDTH//2, rect.bottom)
                def image():
                    return np.asarray(screen.grab(box))[:, :, 0]
                strip = locate(image())
                if strip and (state := read_bands(image(), strip)) and state[0] > 4:
                    break
            time.sleep(.05)
        else:
            raise RuntimeError("No foreground signal")
        y = rect.top + sum(strip[1:])//2
        old = POINT()
        user.GetCursorPos(c.byref(old))
        user.SetCursorPos(x+25, y)
        time.sleep(2)
        events = []
        samples = []
        load = []
        process = psutil.Process(child.pid)
        process.cpu_percent()
        psutil.cpu_percent()
        next_poll = clock() + 1_000_000_000
        def check():
            if focused(child.pid) != hwnd:
                raise RuntimeError("Focus lost")
        def observe(seconds):
            nonlocal next_poll
            until = clock()+int(seconds*1e9)
            while clock() < until:
                check()
                frame = image()
                stamp = clock()
                sample = read_bands(frame, strip)
                if sample is None:
                    raise RuntimeError("Invalid marker")
                samples.append((stamp,*sample))
                if stamp >= next_poll:
                    load.append((stamp,psutil.cpu_percent(),process.cpu_percent(),
                                 process.memory_info().rss))
                    next_poll = stamp + 1_000_000_000
                time.sleep(.002)
        try:
            observe(.4)
            started = clock()
            for i in range(count):
                for name, key in [('mouse',0),('keyboard',0x65),('adapter',0x77)]:
                    check()
                    if any(user.GetAsyncKeyState(k)&0x8000 for k in (1,16,17,18,0x65,0x77)):
                        raise RuntimeError("Expected released controls")
                    if not key:
                        pt = POINT()
                        user.GetCursorPos(c.byref(pt))
                        target = user.WindowFromPoint(pt)
                        if user.GetAncestor(c.c_void_p(target),2) != hwnd:
                            raise RuntimeError("Pointer outside probe")
                    def edge(down):
                        events.append((clock(),name,down))
                        if key:
                            user.keybd_event(key,user.MapVirtualKeyW(key,0),0 if down else 2,0)
                        else:
                            user.mouse_event(2 if down else 4,0,0,0,0)
                    check()
                    edge(True)
                    try:
                        observe(.23)
                    finally:
                        edge(False)
                    if seconds:
                        deadline = started + seconds*1e9*(len(events)//2)/(3*count)
                        if clock() + 250_000_000 > deadline:
                            raise RuntimeError("Missed trial deadline")
                        observe((deadline-clock())/1e9)
                    else:
                        observe(.31 + (i*37%83)/1000)
        finally:
            user.SetCursorPos(old.x,old.y)
            for name,rows in [('events',events),('samples',samples),('load',load)]:
                with (out/(name+'.csv')).open('x',newline='') as f:
                    csv.writer(f).writerows(rows)
            if focused(child.pid)==hwnd:
                user.PostMessageW(c.c_void_p(hwnd),0x10,0,0)
        child.wait(timeout=10)


def main():
    parser=argparse.ArgumentParser()
    for arg in ('exe','rom','out'):
        parser.add_argument('--'+arg,type=Path,required=True)
    parser.add_argument('--standard',choices=['pal','ntsc'],default='pal')
    parser.add_argument('--buffers',type=int,choices=[10,6,4,3,2],default=10)
    parser.add_argument('--count',type=int,default=10)
    parser.add_argument('--mode',choices=['standard','low'],default='standard')
    parser.add_argument('--prediction',choices=['off','control','one','three'],default='off')
    parser.add_argument('--cpus',default='2,4,6,8')
    parser.add_argument('--seconds',type=int,default=0)
    opts=parser.parse_args()
    if opts.seconds and opts.seconds < opts.count*2:
        parser.error('Allow at least two seconds per input group')
    if opts.count<1 or (opts.mode=='low' and opts.buffers!=10):
        parser.error('Use a positive count and only sweep buffers in standard mode')
    out=opts.out.resolve()
    out.mkdir(parents=True)
    disk=out/'local.adf'
    disk.write_bytes(signal_disk.build())
    env=dict(os.environ,COPPERSCREEN_LOCAL_TRACE=str(out/'trace.csv'),
             COPPERSCREEN_LOCAL_BUFFERS=str(opts.buffers))
    for key in ('MODE','CPUS','REPORT'):
        env.pop('COPPERSCREEN_LOCAL_'+key, None)
    if opts.prediction!='off':
        cpus=opts.cpus.split(',')
        if len(cpus)!=4 or len(set(cpus))!=4 or not all(x.isdecimal() for x in cpus):
            parser.error('Supply four distinct logical CPUs')
        env.update(COPPERSCREEN_LOCAL_MODE='ordinary' if opts.prediction=='control' else 'parallel',
                   COPPERSCREEN_LOCAL_REPORT=str(out/'prediction.json'),
                   COPPERSCREEN_LOCAL_CPUS=','.join(cpus[:2] if opts.prediction=='one' else cpus))
    (out/'options.json').write_text(json.dumps({k:v for k,v in vars(opts).items() if k not in ('rom','out','exe')}))
    profile='default' if opts.standard=='pal' else 'lightweight-a500-ntsc-kickstart13'
    exe=opts.exe.resolve()
    child=subprocess.Popen([exe,'--latency-mode',opts.mode,'--profile',profile,'--kickstart',opts.rom.resolve(),
                            '--floppy-sounds','off',disk],cwd=exe.parent,env=env)
    try:
        capture(child,out,opts.count,opts.seconds)
    finally:
        if child.poll() is None:
            child.kill()
            child.wait()
    if opts.prediction!='off':
        data=json.loads((out/'prediction.json').read_text())
        if data['error'] or not data['fields'] or (opts.prediction!='control' and not data['hits']):
            raise RuntimeError(f"Unverified prediction: {data}")
    from report import summarize
    print(summarize(out))


if __name__=='__main__':
    main()
