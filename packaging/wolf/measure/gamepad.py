"""Client-side virtual controller and guest-observed hotplug checks."""
import json
import os
import time

import analyze


def preflight():
    try:
        import evdev
    except ImportError as error:
        raise RuntimeError("Gamepad trials require python-evdev on the Linux client") from error
    if not os.access("/dev/uinput", os.W_OK):
        raise RuntimeError("The test client needs access to /dev/uinput")


def create_device():
    # A standard Xbox 360 evdev layout for Moonlight's SDL game controller.
    # Wolf independently presents the paired client's PS override to the app.
    from evdev import AbsInfo, UInput, ecodes as e
    stick = AbsInfo(0, -32768, 32767, 0, 0, 0)
    trigger = AbsInfo(0, 0, 255, 0, 0, 0)
    hat = AbsInfo(0, -1, 1, 0, 0, 0)
    buttons = [e.BTN_SOUTH, e.BTN_EAST, e.BTN_NORTH, e.BTN_WEST, e.BTN_TL, e.BTN_TR,
               e.BTN_SELECT, e.BTN_START, e.BTN_MODE, e.BTN_THUMBL, e.BTN_THUMBR]
    axes = [(e.ABS_X, stick), (e.ABS_Y, stick), (e.ABS_Z, trigger),
            (e.ABS_RX, stick), (e.ABS_RY, stick), (e.ABS_RZ, trigger),
            (e.ABS_HAT0X, hat), (e.ABS_HAT0Y, hat)]
    return UInput({e.EV_KEY: buttons, e.EV_ABS: axes}, name="CopperScreen test gamepad",
                  vendor=0x045e, product=0x028e, version=0x0114, bustype=e.BUS_USB)


class RecoveryFailure(Exception):
    """The live path remained observable but the expected transition failed."""


class Gamepad:
    inventory = "Wolf DualSense"
    inventory_event = "wolf"

    def available(self, pad):
        return pad["accessible"]

    def __init__(self, screen, pid, spec, strip, read_pads, trace):
        self.screen, self.pid, self.spec, self.strip = screen, pid, spec, strip
        self.read_pads, self.trace = read_pads, trace
        self.device = None
        self.origin = time.monotonic()

    def log(self, event, **values):
        entry = dict(event=event, elapsed_ms=round((time.monotonic() - self.origin) * 1000, 3), **values)
        self.trace.write(json.dumps(entry) + "\n")
        self.trace.flush()

    def focus(self):
        if not self.screen.focused(self.pid):
            raise RuntimeError("Moonlight lost focus during gamepad trial")

    def wait_pad(self, present):
        deadline = time.monotonic() + 15
        while True:
            self.focus()
            pads = self.read_pads()
            self.log(self.inventory_event, pads=pads)
            if len(pads) > 1:
                raise RuntimeError(f"Ambiguous {self.inventory} pad inventory")
            if present and pads and self.available(pads[0]):
                return
            if not present and not pads:
                return
            if time.monotonic() >= deadline:
                if present and pads:
                    raise RuntimeError(f"{self.inventory} is inaccessible")
                raise RecoveryFailure(f"{self.inventory} did not " + ("appear" if present else "disappear"))
            time.sleep(0.25)

    def attach(self):
        self.focus()
        self.device = create_device()
        self.log("attached")
        self.wait_pad(True)

    def close(self):
        if self.device is not None:
            device, self.device = self.device, None
            device.close()
            self.log("detached")

    def fire(self, pressed):
        from evdev import ecodes as e
        self.device.write(e.EV_KEY, e.BTN_SOUTH, int(pressed))
        self.device.syn()

    def click(self):
        self.focus()
        try:
            down = time.time_ns()
            self.fire(True)
            submitted = time.time_ns()
            time.sleep(0.2)
        finally:
            self.fire(False)
        return down, submitted, time.time_ns()

    def right(self, pressed):
        from evdev import ecodes as e
        self.device.write(e.EV_ABS, e.ABS_HAT0X, int(pressed))
        self.device.syn()

    def prepare(self):
        existing = self.read_pads()
        self.log("initial_inventory", pads=existing)
        if existing:
            raise RuntimeError(f"Start without other {self.inventory} pads")
        self.attach()
        # The ordinary desktop assignment overlay needs neutral, then right.
        # A previously assigned pad can also receive this harmless gesture.
        for _ in range(3):
            time.sleep(0.75)
            self.focus()
            self.right(True)
            time.sleep(0.15)
            self.right(False)
        self.log("initial_port_2")
        self.observe(False, "initial neutral", neutral=True)
        self.fire(True)
        self.observe(True, "port 2 check")
        self.fire(False)
        self.observe(False, "initial release")

    def observe(self, expected, phase, *, neutral=False, dwell=0.15):
        """Require a stable state across advancing fields, rejecting frozen pictures."""
        start = time.monotonic()
        first = previous = None
        advances = stable = 0
        last_change = start
        self.log("observe", phase=phase)
        while time.monotonic() - start < 2:
            self.focus()
            state = analyze.read_bands(self.screen.sample(self.spec["x"], self.spec["height"]), self.strip)
            now = time.monotonic()
            self.log("sample", state=state)
            if state is None:
                raise RuntimeError(f"Unreadable guest marker during {phase}")
            field, mouse, fire = state
            if mouse:
                raise RecoveryFailure(f"Fire reached the mouse port during {phase}")
            if previous is not None:
                delta = (field - previous[0]) % 256
                if delta > 127 or (not delta and state != previous):
                    raise RuntimeError(f"Guest counter discontinuity during {phase}")
                if delta:
                    advances += 1
                    stable += 1
                    last_change = now
            previous = state
            if fire != expected:
                if neutral or first is not None:
                    raise RecoveryFailure(f"Unstable fire during {phase}")
            elif first is None:
                first, stable = now, 0
            elif stable >= 3 and now - first >= dwell:
                return first
            time.sleep(0.01)
        if advances < 3 or now - last_change > 0.25:
            raise RuntimeError(f"Guest counter stalled during {phase}")
        raise RecoveryFailure(f"No stable fire={int(expected)} during {phase}")

    def recover(self):
        result = dict(status="FAIL")
        try:
            self.wait_pad(True)
            self.observe(False, "before hold", neutral=True)
            self.fire(True)
            self.observe(True, "held fire")
            # Deliberately destroy the device without sending a button-up.
            # Prove release before a replacement can mask a stuck button.
            disconnected = time.monotonic()
            self.close()
            result["unplug_at_ms"] = round((disconnected - self.origin) * 1000, 3)
            released = self.observe(False, "release on removal")
            result["release_ms"] = round((released - disconnected) * 1000, 3)
            self.wait_pad(False)
            self.observe(False, "while disconnected", neutral=True)
            self.attach()
            # No right gesture here. Exercise the app's normal rebinding path.
            self.observe(False, "reconnected neutral", neutral=True, dwell=1)
            self.fire(True)
            self.observe(True, "fire after reconnect")
            self.fire(False)
            self.observe(False, "release after reconnect")
            self.close()
            self.wait_pad(False)
            result["status"] = "PASS"
        except RecoveryFailure as error:
            result["reason"] = str(error)
        finally:
            self.close()
        self.log("recovery", **result)
        return result
