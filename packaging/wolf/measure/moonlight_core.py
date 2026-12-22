"""x64 bindings for moonlight-common-c ab8181c. Loopback transport only."""
import ctypes as c
from http.client import HTTPConnection, HTTPSConnection
import secrets
import ssl
import time
from urllib.parse import urlencode
import uuid
from xml.etree import ElementTree

P, S, I = c.c_void_p, c.c_char_p, c.c_int
HOST = "127.0.0.1"


class Request(c.Structure):
    _fields_ = [("path", S), ("query", S), ("https", c.c_bool), ("pin", S),
                ("timeout", c.c_uint), ("content", S), ("body", P), ("size", c.c_size_t)]


class Server(c.Structure):
    _fields_ = [("address", S), ("version", S), ("gfe", S), ("url", S), ("codecs", I)]


class Config(c.Structure):
    _fields_ = [(name, I) for name in "width height fps bitrate packetSize remote audio formats refresh space range encryption".split()] + [
        ("key", c.c_ubyte * 16), ("iv", c.c_ubyte * 16)]


class Entry(c.Structure):
    pass


Entry._fields_ = [("next", c.POINTER(Entry)), ("data", P), ("length", I), ("type", I)]


class Unit(c.Structure):
    _fields_ = [("number", I), ("type", I), ("latency", c.c_uint16),
                ("received", c.c_uint64), ("queued", c.c_uint64), ("pts", c.c_uint64),
                ("rtp", c.c_uint32), ("length", I), ("head", c.POINTER(Entry))]


def load(path):
    lib = c.CDLL(str(path.resolve(strict=True)))
    lib.LiGenerateClientKeyPair.restype = c.POINTER(S * 2)
    lib.LiAllocatePairingContext.restype = P
    lib.LiNextPairingStep.argtypes = [P, c.POINTER(c.POINTER(Request)), S, c.c_size_t]
    lib.LiGetLaunchUrlQueryParameters.restype = S
    return lib


def exchange(folder, path, pin=None, timeout=15, body=None, content=None):
    if pin:
        # Sunshine has a self-signed identity. Match the exact pairing certificate
        # on this socket before sending the request or any launch parameters.
        ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
        ctx.check_hostname = False
        ctx.verify_mode = ssl.CERT_NONE
        ctx.load_cert_chain(folder / "client.pem", folder / "key.pem")
        conn = HTTPSConnection(HOST, 47984, context=ctx, timeout=timeout)
    else:
        conn = HTTPConnection(HOST, 47989, timeout=timeout)
    try:
        conn.connect()
        if pin and conn.sock.getpeercert(binary_form=True) != ssl.PEM_cert_to_DER_cert(pin.decode()):
            raise RuntimeError("Sunshine identity changed")
        conn.request("GET" if body is None else "POST", path, body,
                     {"Content-Type": content} if content else {})
        response = conn.getresponse()
        if response.status != 200:
            raise RuntimeError(f"Sunshine HTTP {response.status}")
        return response.read(2**20)
    finally:
        conn.close()


def pair(lib, folder):
    folder.mkdir(exist_ok=False)
    keys = lib.LiGenerateClientKeyPair(None)
    if not keys:
        raise RuntimeError("Moonlight identity creation failed")
    try:
        cert, key = keys.contents
    finally:
        lib.LiFreeClientKeyPair(keys)
    (folder / "client.pem").write_bytes(cert)
    (folder / "key.pem").write_bytes(key)
    uid = secrets.token_hex(8).encode()
    pin = f"{secrets.randbelow(10000):04d}".encode()
    config = (S * 6)(pin, cert, key, uid, b"CopperScreen", None)
    ctx = lib.LiAllocatePairingContext(config)
    if not ctx:
        raise RuntimeError("Moonlight pairing initialization failed")
    print("Enter this PIN in local Sunshine:", pin.decode(), flush=True)
    data = server = None
    try:
        while True:
            owned = c.POINTER(Request)()
            code = lib.LiNextPairingStep(ctx, c.byref(owned), data, len(data or b""))
            if code != 1:
                break
            req = owned.contents
            try:
                if req.https:
                    server = req.pin
                    if not server:
                        raise RuntimeError("Missing server certificate")
                path = req.path + (b"?" + req.query if req.query else b"")
                data = exchange(folder, path.decode(), server if req.https else None,
                                req.timeout / 1000 or 120, c.string_at(req.body, req.size) if req.body else None,
                                req.content.decode() if req.content else None)
            finally:
                lib.LiFreeHttpRequestData(owned)
        if code or not server:
            raise RuntimeError(f"Pairing failed ({code})")
        (folder / "uid").write_bytes(uid)
        (folder / "server.pem").write_bytes(server)
    finally:
        lib.LiFreePairingContext(P(ctx))


class Local:
    def __init__(self, folder):
        self.folder = folder
        self.uid = (folder / "uid").read_text()
        self.pin = (folder / "server.pem").read_bytes()
        if not self.pin:
            raise ValueError("Empty Sunshine certificate")

    def get(self, action, extra="", **params):
        query = urlencode(dict(uniqueid=self.uid, uuid=uuid.uuid4().hex, **params))
        # Sunshine may reprobe the GPU before launching the app.
        timeout = 90 if action == "launch" else 30
        xml = ElementTree.fromstring(exchange(self.folder, f"/{action}?{query}{extra}", self.pin, timeout))
        if xml.get("status_code") != "200":
            raise RuntimeError(f"Sunshine rejected {action} ({xml.get('status_code')})")
        return xml

    def launch(self, lib, spec, bitrate):
        info = self.get("serverinfo")
        if info.findtext("PairStatus") != "1" or info.findtext("currentgame") != "0":
            raise RuntimeError("Require paired idle Sunshine")
        app, = [a.findtext("ID") for a in self.get("applist").iter("App") if a.findtext("AppTitle") == spec["app"]]
        cfg = Config(spec["width"], spec["height"], spec["fps"], bitrate, 1024, 0, 0x302ca, 1)
        cfg.key[:] = secrets.token_bytes(16)
        cfg.iv[:4] = secrets.token_bytes(4)
        server = Server(HOST.encode(), info.findtext("appversion").encode(),
                        info.findtext("GfeVersion", "3.23.0.74").encode(), None,
                        int(info.findtext("ServerCodecModeSupport", "1")))
        result = self.get("launch", lib.LiGetLaunchUrlQueryParameters().decode(), appid=app,
                          mode=f"{cfg.width}x{cfg.height}x{cfg.fps}", additionalStates=1, sops=0,
                          rikey=bytes(cfg.key).hex(), rikeyid=int.from_bytes(cfg.iv[:4], "big"),
                          localAudioPlayMode=0, surroundAudioInfo=0x30002, remoteControllersBitmap=0, gcmap=0)
        return app, server, cfg, result.findtext("sessionUrl0")

    def cancel(self, app):
        current = self.get("serverinfo").findtext("currentgame")
        if current == app:
            self.get("cancel")
            for _ in range(20):
                if self.get("serverinfo").findtext("currentgame") == "0":
                    return
                time.sleep(0.25)
            raise RuntimeError("Sunshine did not return to idle")
        elif current != "0":
            raise RuntimeError("Host application changed, leaving it running")


def start(lib, server, cfg, url, receiver):
    if not url or not url.startswith(("rtsp://127.0.0.1:", "rtspenc://127.0.0.1:")):
        raise RuntimeError("Expected loopback RTSP session")
    server.url = url.encode()
    video = c.CFUNCTYPE(I, c.POINTER(Unit))(receiver.video)
    audio = c.CFUNCTYPE(None, P, I)(receiver.audio)
    terminated = c.CFUNCTYPE(None, I)(receiver.terminated)
    receiver.callbacks = (video, audio, terminated)
    listener = (P * 16)()
    listener[4] = c.cast(terminated, P)
    dr, ar = (P * 6)(), (P * 6)()
    dr[4], ar[4] = c.cast(video, P), c.cast(audio, P)
    rc = lib.LiStartConnection(c.byref(server), c.byref(cfg), listener, dr, ar, None, 0, None, 0)
    if rc:
        raise RuntimeError(f"Moonlight connection failed ({rc})")
