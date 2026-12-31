#!/usr/bin/env python3
"""Who gets in, against a running Editor. Does not touch Play.
Without a PIN set: access_test.py            With one: access_test.py 1234
With a PIN it ends by locking this computer out for a minute: set the PIN again in Tools > Remote Player to skip the wait.
The ports are the default ones."""
import base64, http.client, json, os, socket, struct, sys

pin = sys.argv[1] if len(sys.argv) > 1 else ""
wrong = "0000" if pin != "0000" else "1111"

def exact(s, n):
    b = b""
    while len(b) < n:
        c = s.recv(n - len(b))
        if not c: raise ConnectionError("closed")
        b += c
    return b

def tcp(first):
    """First answer to a first message through the TCP port."""
    with socket.create_connection(("127.0.0.1", 47800), timeout=5) as s:
        body = json.dumps(first).encode()
        s.sendall(struct.pack(">IB", len(body) + 1, 1) + body)
        n, _ = struct.unpack(">IB", exact(s, 5))
        return json.loads(exact(s, n - 1))

def web(first, host="localhost:47801"):
    """The same through the WebSocket. Returns the HTTP status if it is refused."""
    with socket.create_connection(("127.0.0.1", 47801), timeout=5) as s:
        key = base64.b64encode(os.urandom(16)).decode()
        s.sendall(f"GET /ws HTTP/1.1\r\nHost: {host}\r\nOrigin: http://{host}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: {key}\r\n\r\n".encode())
        head = b""
        while not head.endswith(b"\r\n\r\n"): head += exact(s, 1)
        status = int(head.split()[1])
        if status != 101: return status
        body = json.dumps(first).encode()
        s.sendall(bytes([0x81, 0x80 | len(body), 0, 0, 0, 0]) + body)
        n = exact(s, 2)[1] & 0x7F
        if n == 126: n = struct.unpack(">H", exact(s, 2))[0]
        return json.loads(exact(s, n))

def get(path, headers={}):
    c = http.client.HTTPConnection("127.0.0.1", 47801, timeout=5)
    c.request("GET", path, headers=headers)
    r = c.getresponse()
    return r.status, r.read().decode()

hello = lambda token: {"t": "hello", "token": token}
refused = lambda m: m["t"] == "error"

for name in ["localhost", "my-mac", "my-mac.local", "192.168.1.20", "[::1]", "pc.tail1234.ts.net"]:
    assert get("/", {"Host": name + ":47801"})[0] == 200, name
for name in ["evil.example", "192.168.1.20.evil.example", "evil.example.", "local.evil.example"]:
    for path in ["/", "/control/status"]:
        assert get(path, {"Host": name + ":47801"})[0] == 403, (name, path)
    assert web(hello(pin), name + ":47801") == 403, name
print("OK only local names")

if not pin:
    for way in (tcp, web):
        assert not refused(way(hello(""))), "asks for a PIN"
        assert not refused(way(hello("1234"))), "a PIN remembered by the browser gets in the way"
    assert '"state"' in get("/control/status")[1]
    print("OK open without a PIN")
    sys.exit()

for way in (tcp, web):
    assert not refused(way(hello(pin))), f"{way.__name__}: right PIN refused"
    for first in [hello(""), {"t": "hello"}, {"t": "cmd", "c": "play"}, {"t": "video", "d": True}]:
        m = way(first)
        assert refused(m) and m["m"] == "bad token" and m["pin"], (way.__name__, first, m)
assert get("/control/status")[0] == get("/control/stop")[0] == 401
status, body = get("/control/status", {"X-Pin": pin})
assert status == 200 and '"state"' in body
page = get("/")[1]
assert pin not in page, "the page gives the PIN away"
print("OK the PIN is needed by TCP, WebSocket and /control")

for way in (tcp, web): assert way(hello(wrong))["m"] == "bad token"
assert get("/control/status", {"X-Pin": wrong})[0] == 401
assert not refused(tcp(hello(pin))), "locked too soon"
answers = [tcp(hello(wrong))["m"] for _ in range(5)]
assert answers == ["bad token"] * 4 + ["locked"], answers
for way in (tcp, web):
    m = way(hello(pin))
    assert refused(m) and m["m"] == "locked" and 0 < m["wait"] <= 60, m
assert get("/control/status", {"X-Pin": pin})[0] == 429
print("OK locked after 5 wrong ones in a row, even for the right one")
