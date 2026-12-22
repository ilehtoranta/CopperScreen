"""x64 Windows-only bindings for the dedicated Sunshine test rig."""
from contextlib import contextmanager, ExitStack
import ctypes as c
from ctypes import byref, c_uint, c_void_p as ptr, c_uint64
from ctypes.wintypes import POINT
import struct
from uuid import UUID

import mss
import numpy as np

from live_client import WIDTH

user = c.windll.user32
user.GetForegroundWindow.restype = ptr
user.WindowFromPoint.restype = ptr
user.GetAncestor.restype = ptr
kernel = c.windll.kernel32
frequency = c_uint64()
kernel.QueryPerformanceFrequency(byref(frequency))
user.SetProcessDpiAwarenessContext(ptr(-4))


def qpc():
    tick = c_uint64()
    kernel.QueryPerformanceCounter(byref(tick))
    return tick.value * 10**9 // frequency.value


@contextmanager
def decoder_scheduling():
    """Keep the loopback decoder callbacks runnable alongside the MMCSS sampler."""
    process = ptr(-1)  # GetCurrentProcess pseudo-handle
    normal, above_normal = 0x20, 0x8000
    previous = kernel.GetPriorityClass(process)
    if not previous:
        raise c.WinError()
    changed = previous == normal
    if changed and not kernel.SetPriorityClass(process, above_normal):
        raise c.WinError()
    try:
        yield above_normal if changed else previous
    finally:
        if changed and not kernel.SetPriorityClass(process, previous):
            raise c.WinError()


@contextmanager
def capture_scheduling():
    """Register only the calling sampler thread for the Windows Capture task."""
    avrt = c.WinDLL("avrt", use_last_error=True)
    register = avrt.AvSetMmThreadCharacteristicsW
    register.argtypes, register.restype = [c.c_wchar_p, c.POINTER(c_uint)], ptr
    handle = register("Capture", byref(c_uint()))
    if not handle:
        raise c.WinError(c.get_last_error())
    try:
        yield
    finally:
        if not avrt.AvRevertMmThreadCharacteristics(ptr(handle)):
            raise c.WinError(c.get_last_error())


def foreground(pid):
    hwnd, owner = user.GetForegroundWindow(), c_uint()
    if hwnd and user.GetWindowThreadProcessId(ptr(hwnd), byref(owner)) and owner.value == pid:
        return hwnd


@contextmanager
def awake():
    # ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED. Scoped to
    # this thread. Windows lock, screen saver and user focus still apply.
    set_state = kernel.SetThreadExecutionState
    previous = set_state(c_uint(0x80000003))
    if not previous:
        raise RuntimeError("Cannot request an active display for the live trial")
    try:
        yield
    finally:
        if not set_state(c_uint(previous)):
            raise RuntimeError("Could not restore the thread's execution state")


def display():
    if user.GetSystemMetrics(80) != 1:
        raise RuntimeError("Use a single active display")
    # DEVMODEW, current mode, no driver extension.
    mode = c.create_string_buffer(220)
    struct.pack_into("<H", mode, 68, 220)
    if not user.EnumDisplaySettingsW(None, -1, byref(mode)):
        raise c.WinError()
    return struct.unpack_from("<II4xI", mode, 172)


class Screen:
    focused = staticmethod(foreground)

    def __init__(self):
        self.grabber = mss.MSS()

    def sample(self, x, height):
        return np.asarray(self.grabber.grab((x, 0, x + WIDTH, height)))[:, :, 1].copy()

    def mouse(self, pid, down):
        if down:
            point = POINT()
            window = foreground(pid)
            if (not window or not user.GetCursorPos(byref(point)) or user.GetAsyncKeyState(1) & 0x8000
                    or user.GetAncestor(ptr(user.WindowFromPoint(point)), 2) != window):
                raise RuntimeError("Require released mouse inside foreground Moonlight")
        # INPUT union, x64 MOUSEINPUT.dwFlags at byte 20.
        data = c.create_string_buffer(40)
        struct.pack_into("<I", data, 20, 2 if down else 4)
        if user.SendInput(1, byref(data), 40) != 1:
            raise RuntimeError("Windows rejected mouse input")

    def close_window(self, pid):
        if window := foreground(pid):
            user.PostMessageW(ptr(window), 0x10, 0, 0)


def guid(value):
    return c.create_string_buffer(UUID(value).bytes_le, 16)


def checked(hr):
    if hr < 0:
        raise RuntimeError(f"WASAPI HRESULT {hr & 0xffffffff:#x}")


def method(obj, index, *types):
    address = c.cast(obj, c.POINTER(c.POINTER(ptr))).contents[index]
    return c.WINFUNCTYPE(c.c_long, ptr, *types)(address)


@contextmanager
def loopback(*, start=True):
    """Use one COM apartment for endpoint acquisition, packet reads and release."""
    ole = c.windll.ole32
    with ExitStack() as cleanup:
        checked(ole.CoInitializeEx(None, 0))
        cleanup.callback(ole.CoUninitialize)
        devices, endpoint, client, fmt, capture = (ptr() for _ in range(5))
        checked(ole.CoCreateInstance(guid("bcde0395-e52f-467c-8e3d-c4579291692e"), None, 1,
                                     guid("a95664d2-9614-4f35-a746-de8db63617e6"), byref(devices)))
        cleanup.callback(method(devices, 2), devices)
        checked(method(devices, 4, c_uint, c_uint, ptr)(devices, 0, 0, byref(endpoint)))
        cleanup.callback(method(endpoint, 2), endpoint)
        checked(method(endpoint, 3, ptr, c_uint, ptr, ptr)(
            endpoint, guid("1cb9ad4c-dbfa-4c32-b178-c2f568a703b2"), 1, None, byref(client)))
        cleanup.callback(method(client, 2), client)
        checked(method(client, 8, ptr)(client, byref(fmt)))
        cleanup.callback(ole.CoTaskMemFree, fmt)
        tag, channels, hz, _, align, bits, extra = struct.unpack("<HHIIHHH", c.string_at(fmt, 18))
        if tag == 65534 and extra >= 22:
            if c.string_at(fmt.value + 24, 16) == UUID("00000003-0000-0010-8000-00aa00389b71").bytes_le:
                tag = 3
        if (tag, channels, hz, align, bits) != (3, 2, 48000, 8, 32):
            raise RuntimeError(f"Set default render device to 48 kHz stereo (got {hz} Hz, {channels} channels)")
        checked(method(client, 3, c_uint, c_uint, c_uint64, c_uint64, ptr, ptr)(
            client, 0, 0x20000, 2_000_000, 0, fmt, None))
        checked(method(client, 14, ptr, ptr)(
            client, guid("c8adbd64-e71e-48a0-a4de-185c395cd317"), byref(capture)))
        cleanup.callback(method(capture, 2), capture)
        if start:
            checked(method(client, 10)(client))
            cleanup.callback(method(client, 11), client)
        yield Packets(capture)


class Packets:
    def __init__(self, capture):
        self.capture = capture
        self.read = method(capture, 3, ptr, ptr, ptr, ptr, ptr)
        self.release = method(capture, 4, c_uint)
        self.pending = method(capture, 5, ptr)
        self.first = True

    def drain(self):
        data, count, flags, stamp = ptr(), c_uint(), c_uint(), c_uint64()
        while True:
            checked(self.pending(self.capture, byref(count)))
            if not count.value:
                return
            checked(self.read(self.capture, byref(data), byref(count), byref(flags), None, byref(stamp)))
            try:
                if flags.value & 4 or (flags.value & 1 and not self.first):
                    raise RuntimeError("Invalid WASAPI timestamp or discontinuous audio")
                self.first = False
                size = count.value * 8
                pcm = bytes(size) if flags.value & 2 else c.string_at(data, size)
            finally:
                checked(self.release(self.capture, count))
            yield stamp.value * 100, pcm


class Xbox:
    """One temporary ViGEm target. Removal deliberately sends no neutral report."""
    def __init__(self, path):
        self.api = api = c.CDLL(str(path.resolve(strict=True)))
        api.vigem_alloc.restype = api.vigem_target_x360_alloc.restype = ptr
        self.stack = ExitStack()
        try:
            self.client = ptr(api.vigem_alloc())
            if not self.client:
                raise RuntimeError("ViGEm client allocation failed")
            self.stack.callback(api.vigem_free, self.client)
            self.check(api.vigem_connect(self.client))
            self.stack.callback(api.vigem_disconnect, self.client)
            self.pad = ptr(api.vigem_target_x360_alloc())
            if not self.pad:
                raise RuntimeError("ViGEm target allocation failed")
            self.stack.callback(api.vigem_target_free, self.pad)
            self.check(api.vigem_target_add(self.client, self.pad))
            self.stack.callback(self.remove)
        except BaseException:
            self.close()
            raise

    @staticmethod
    def check(code):
        if code != 0x20000000:
            raise RuntimeError(f"ViGEm error {code:#x}")

    def update(self, buttons):
        self.check(self.api.vigem_target_x360_update(self.client, self.pad, XusbReport(buttons)))

    def remove(self):
        self.check(self.api.vigem_target_remove(self.client, self.pad))

    def close(self):
        self.stack.close()


class XusbReport(c.Structure):
    _fields_ = [("buttons", c.c_ushort), ("triggers", c.c_ubyte * 2), ("sticks", c.c_short * 4)]
