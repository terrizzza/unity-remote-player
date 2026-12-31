#!/usr/bin/env python3
"""End-to-end check against a running Editor: stream, H.264, Play/Stop, picture limits, fit to window, key, mouse, touch, gamepad.
Usage: protocol_test.py [host] [port] [PIN]"""
import json, os, socket, struct, sys, tempfile, time

host = sys.argv[1] if len(sys.argv) > 1 else "127.0.0.1"
port = int(sys.argv[2]) if len(sys.argv) > 2 else 47800
token = sys.argv[3] if len(sys.argv) > 3 else ""

def connect():
    s = socket.create_connection((host, port), timeout=5)
    s.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
    send(s, {"t": "hello", "token": token})
    return s

def send(s, msg):
    body = json.dumps(msg).encode()
    s.sendall(struct.pack(">IB", len(body) + 1, 1) + body)

def recv_exact(s, n):
    b = b""
    while len(b) < n:
        c = s.recv(n - len(b))
        if not c: raise ConnectionError("closed")
        b += c
    return b

def read(s):
    n, t = struct.unpack(">IB", recv_exact(s, 5))
    p = recv_exact(s, n - 1)
    return t, (json.loads(p) if t == 1 else p)

def pump(s, seconds, want_state=None):
    """Read for a while, ack frames. Returns (frames, last_state, last_jpeg)."""
    end, frames, state, jpg = time.time() + seconds, 0, None, None
    while time.time() < end:
        t, p = read(s)
        if t == 2:
            frames += 1; jpg = p; send(s, {"t": "ack"})
        elif p.get("t") == "state":
            state = p["s"]
            if want_state and state == want_state: return frames, state, jpg
    return frames, state, jpg

def short_side(jpg):
    i = 2
    while jpg[i + 1] not in (0xC0, 0xC2):
        i += 2 + struct.unpack(">H", jpg[i + 2:i + 4])[0]
    return min(struct.unpack(">HH", jpg[i + 5:i + 9]))

def video(s, seconds=2):
    """H.264 and JPEG frames received in that time."""
    end, n = time.time() + seconds, [0, 0]
    while time.time() < end:
        t, p = read(s)
        if t == 4: n[0] += 1; send(s, {"t": "ack", "b": 4})
        elif t == 2: n[1] += 1; send(s, {"t": "ack"})
    return n

def reconnect_until(state, timeout=60):
    end = time.time() + timeout
    while time.time() < end:
        try:
            s = connect()
            _, st, _ = pump(s, 3, state)
            if st == state: return s
            s.close()
        except (OSError, ConnectionError):
            time.sleep(0.5)
    raise SystemExit(f"FAIL: never reached state {state}")

def view(s, seconds=1.5):
    """Last Game view size and size list received in that time."""
    end, size, sizes = time.time() + seconds, None, None
    while time.time() < end:
        t, p = read(s)
        if t == 2: send(s, {"t": "ack"})
        elif p.get("t") == "state": size = (p["w"], p["h"])
        elif p.get("t") == "sizes": sizes = p
    return size, sizes

s = connect()
frames, state, jpg = pump(s, 3)
assert frames > 0 and jpg[:2] == b"\xff\xd8", "no JPEG frames"
open(os.path.join(tempfile.gettempdir(), "urp-frame-edit.jpg"), "wb").write(jpg)
print(f"OK stream in {state}: {frames / 3:.0f} fps, {len(jpg)} bytes/frame")

send(s, {"t": "video", "d": True}); video(s, 0.5); h264, jpegs = video(s)
if h264:  # only where the Editor can encode it
    assert jpegs == 0, "both H.264 and JPEG"
    other = connect(); send(other, {"t": "video", "d": True}); send(other, {"t": "quality", "side": 240, "kbps": 1000}); video(other, 0.5)
    assert video(other)[0] > 5, "no H.264 with limits"
    other.close()
    print(f"OK H.264: {h264 / 2:.0f} fps, and with limits at the same time")
send(s, {"t": "video"}); video(s, 0.5); assert video(s, 1)[1] > 0, "did not go back to JPEG"

_, before = view(connect())
send(s, {"t": "fit", "x": 700, "y": 500, "d": True})
size, sizes = view(s); assert size == (700, 500) and sizes["fit"], (size, sizes)
send(s, {"t": "fit", "x": 500, "y": 700})
size, _ = view(s); assert size == (500, 700), f"resize ignored: {size}"
other = connect(); send(other, {"t": "fit", "x": 300, "y": 300})
size, sizes = view(other); assert size == (500, 700) and not sizes["fit"], "taken without asking"
send(other, {"t": "fit", "x": 300, "y": 400, "d": True})
size, _ = view(other); assert size == (300, 400), f"not taken: {size}"
_, sizes = view(s, 1); assert not sizes["fit"], "the previous viewer still thinks it has it"
send(s, {"t": "size", "b": before["sel"]}); view(s, 1)
send(other, {"t": "fit", "x": 320, "y": 400}); _, sizes = view(connect())
assert sizes["sel"] == before["sel"] and not sizes["fit"], "picking a size did not end it"
send(other, {"t": "fit", "x": 300, "y": 400, "d": True}); view(other, 1)
send(other, {"t": "fit"}); _, sizes = view(other); assert sizes["sel"] == before["sel"], "not given up"
send(other, {"t": "fit", "x": 300, "y": 400, "d": True}); view(other, 1); other.close()
time.sleep(12); _, sizes = view(connect())
assert sizes["sel"] == before["sel"], "did not go back when its viewer left"
print("OK fit to window")
s.close(); s = connect(); send(s, {"t": "fit", "x": 640, "y": 360, "d": True}); view(s, 1)

send(s, {"t": "cmd", "c": "play"})
try: pump(s, 1)  # closing at once can discard the command
except (OSError, ConnectionError): pass
s.close()  # entering Play mode reloads the domain and drops the socket
s = reconnect_until("playing")
send(s, {"t": "fit", "x": 640, "y": 360})
size, sizes = view(s); assert sizes["fit"] and sizes["sel"] != before["sel"], "fit lost when entering Play"
send(s, {"t": "size", "b": before["sel"]})
frames, _, jpg = pump(s, 3)
open(os.path.join(tempfile.gettempdir(), "urp-frame-play.jpg"), "wb").write(jpg)
print(f"OK playing, {frames / 3:.0f} fps")

send(s, {"t": "quality", "side": 240, "kbps": 3000}); pump(s, 1)
frames, _, jpg = pump(s, 3)
assert abs(short_side(jpg) - 240) <= 1, f"quality ignored: {short_side(jpg)}p"
assert frames * len(jpg) * 8 / 3 < 3000000 * 1.5, "data limit ignored"
print(f"OK 240p and 3 Mb/s at most: {frames / 3:.0f} fps, {frames * len(jpg) * 8 / 3e6:.1f} Mb/s")
send(s, {"t": "quality"}); pump(s, 1)

for msg in [
    {"t": "key", "k": "Space", "d": True}, {"t": "key", "k": "Space", "d": False},
    {"t": "mouse", "x": 0.25, "y": 0.25}, {"t": "btn", "b": 0, "d": True}, {"t": "btn", "b": 0, "d": False},
    {"t": "scroll", "x": 0, "y": -1},
    {"t": "touch", "b": 0, "s": "began", "x": 0.75, "y": 0.75}, {"t": "touch", "b": 0, "s": "ended", "x": 0.75, "y": 0.75},
    {"t": "pad", "b": 1 << 6}, {"t": "pad", "b": 0},
    {"t": "motion", "v": [0, -1, 0, 0.5, 0, 0, 0, 0, 0, 1]},
]:
    send(s, msg); pump(s, 0.3)
print("sent key, mouse, scroll, touch, gamepad, motion")

send(s, {"t": "cmd", "c": "pause"}); _, st, _ = pump(s, 3, "paused"); print("OK", st)
send(s, {"t": "cmd", "c": "pause"}); _, st, _ = pump(s, 3, "playing"); print("OK", st)
send(s, {"t": "cmd", "c": "stop"})
s.close()
s = reconnect_until("editing")
print("OK back to editing")
