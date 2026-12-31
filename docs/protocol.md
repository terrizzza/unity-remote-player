# Protocol

[README](../README.md) · [Architecture](architecture.md) · **Protocol** · [Development](development.md)

Everything a client needs. The reference implementations are [`index.html`](../Packages/com.terrizzza.remoteplayer/Web~/index.html) (WebSocket) and [`protocol_test.py`](../tools/protocol_test.py) (TCP, about 150 lines).

## Transport

| | Address | Framing |
|---|---|---|
| TCP | port 47800 | `[u32 big-endian length][u8 type][payload]`. The length counts the type byte. |
| WebSocket | `ws://<host>:47801/ws` | Text frames are JSON. Binary frames are pictures or sound, without the type byte. |

A client may send at most 64 KB per message, and only JSON. WebSocket messages must not be fragmented.

| Type | Payload | First byte |
|---|---|---|
| 1 | JSON, UTF-8, both directions | |
| 2 | JPEG frame | `0xFF` |
| 3 | Sound | `1` |
| 4 | H.264 frame | `2` |

WebSocket clients tell binary messages apart by that first byte.

## Session

1. Connect and send `{"t":"hello","token":""}`. It must be the first message.
2. `token` is the PIN. Without one set, anything is accepted. A missing or wrong one gets an `error` and the connection closes; an empty one does not count as a try. The same goes for any other first message.
3. The server replays the recent console, then sends `busy`, `sizes` and `state`, and starts streaming.
4. **Acknowledge every frame.** The server stops after a few unacknowledged ones: 3 JPEG frames on the network, 4 on the same machine, 5 of H.264.

**Expect to be disconnected.** Unity reloads its scripting domain when it enters Play or recompiles, and that closes every socket. Reconnect after half a second and say hello again. Settings such as `video`, `audio` and `quality` belong to the connection, so send them again too.

## Client to server

Coordinates go from 0 to 1 over the picture, with **y down**.

### Session and picture

| Message | Meaning |
|---|---|
| `{"t":"ack"}` | JPEG frame received. |
| `{"t":"ack","b":4}` | H.264 frame decoded. |
| `{"t":"ping","ts":123.4}` | Answered with `{"t":"pong","ts":123.4}`. |
| `{"t":"quality","side":720,"kbps":10000}` | Limits for this viewer: short side in pixels (120 or more) and picture data in kb/s (500 or more). 0 or missing means no limit. |
| `{"t":"video","d":true}` | Send H.264 instead of JPEG. Also asks for a fresh key frame after a decoding error. Ignored when the Editor cannot encode it, so keep handling JPEG. `false` goes back to JPEG. |
| `{"t":"audio","d":true}` | Turn sound on or off for this viewer. |
| `{"t":"size","b":3}` | Pick an entry of the Game view's resolution list. |
| `{"t":"fit","x":1320,"y":2868,"d":true}` | Give the Game view the size of this viewer's window, in pixels (at most 4096 on the long side). The last viewer to ask with `d` has it. Without `d` it is a resize, or a claim after reconnecting, and is ignored if another viewer has it or it has ended. Without `x` and `y` its viewer gives it up. It ends when anybody picks another size; 10 s after its viewer leaves, the previous size returns. |

### Editor commands

`{"t":"cmd","c":"play"}`. Commands: `play`, `stop`, `pause` (toggles), `step`, `refresh`, `save`, `recompile`, `restart`, `quit`.

`play` during a compilation waits for it to finish. `restart` while playing only stops Play: send it again once the state is `editing`. `quit` leaves Play by itself.

`save`, `restart` and `quit` never open a dialog. A new scene with changes is saved as `Assets/Untitled.unity`, or the next free name. If something cannot be saved (a read-only file, a window with changes of its own), Unity stays open and `unsaved` in `/control/status` says what.

### Input

Only delivered while the game is playing.

| Message | Fields |
|---|---|
| `{"t":"touch","b":0,"s":"began","x":0.5,"y":0.5}` | `b` finger, `s` one of `began`, `moved`, `ended`, `canceled`. |
| `{"t":"mouse","x":0.5,"y":0.5}` | Pointer position. |
| `{"t":"btn","b":0,"d":true}` | Mouse button: 0 left, 1 right, 2 middle, 3 forward, 4 back. `d` is down. |
| `{"t":"scroll","x":0,"y":-1}` | Wheel, in notches: positive is up and right. Happens at the last `mouse` position. |
| `{"t":"key","k":"Space","d":true}` | `k` is a name of `UnityEngine.InputSystem.Key`. Send `d: true` again while it repeats. |
| `{"t":"text","s":"ñ"}` | Typed text, for input fields. |
| `{"t":"pad","b":64,"lx":0,"ly":0,"rx":0,"ry":0,"lt":0,"rt":0}` | Whole gamepad state. `b` is a mask in the bit order of `GamepadButton`: up, down, left, right, north, east, south, west, left stick, right stick, left shoulder, right shoulder, start, select. |
| `{"t":"motion","v":[ax,ay,az,gx,gy,gz,qx,qy,qz,qw]}` | Acceleration, angular velocity and attitude. |

## Server to client

| Message | Fields |
|---|---|
| `{"t":"state","s":"playing","w":1320,"h":2868}` | `s` is `editing`, `playing`, `paused` or `switching`. `w` and `h` are the Game view's size, not the picture's. |
| `{"t":"busy","s":"compiling","d":"Assembly (3/40)","p":0.07}` | `s` is `compiling`, `importing`, `switching`, `reloading`, `working`, `errors`, or empty when idle. `p` is progress, -1 if unknown. |
| `{"t":"sizes","list":["Free Aspect"],"sel":0,"fit":false,"own":-1}` | The Game view's resolution list. `fit`: this viewer's window sets the size. `own`: the entry that `fit` uses, better hidden, or -1. |
| `{"t":"log","l":0,"m":"text","st":"stack","dom":"a1b2c3d4","n":12}` | `l`: 0 log, 1 warning, 2 error. History is replayed on every connection: skip entries whose `n` you already have for the same `dom`. |
| `{"t":"clear"}` | Empty the console: entering Play with Unity's *Clear on Play* on. |
| `{"t":"pong","ts":123.4}` | |
| `{"t":"error","m":"bad token","wait":0,"pin":true}` | `m` is `bad token` or `locked`: too many wrong tries, and nothing is accepted for `wait` seconds, not even the right one. `pin` is false if the server has a token from before the PIN, of any length. |

### H.264 frame

`[2][key][0 ×6][f64 little-endian capture time in ms][Annex B]`

`key` is 1 for a key frame, which carries its SPS and PPS. Constrained Baseline, frames never reordered. Key frames come only when needed, so after an error ask for one with `video`. A change of size starts with a key frame.

### Sound

`[1][channels][0][0][i32 little-endian sample rate][16-bit little-endian PCM, interleaved]`

About 1.5 Mb/s in 48 kHz stereo. It does not count towards the data limit.

## HTTP

| Path on 47801 | |
|---|---|
| `/` | The web client. |
| `/ws` | WebSocket. Requests from other websites get a 403. |
| `/control/status` | `{"state","compiling","importing","compileErrors","pendingPlay","focused","unsaved"}`. `unsaved` is what the last `save`, `restart` or `quit` could not save, or `""`. |
| `/control/<command>` | `play`, `stop`, `refresh`, `save`, `recompile`, `restart` or `quit`. Answers `{"ok":true}` at once, before running it: poll `status` for the result. |

`/control/*` only answers the computer running Unity. With a PIN set it needs the header `X-Pin: 1234`: without it or with a wrong one it answers 401, and 429 with `{"error":"locked","wait":60}` after too many tries. A token from before the PIN is not asked for here.

Every path answers 403 if the `Host` header is neither an IP address nor a local name (see `IsLocalName`).

---

<p align="center"><a href="https://pocketdunk.terrizzza.com/en/"><img src="../.github/pocket-dunk-firma.png" width="100%" alt="Pocket Dunk: Infinite Basketball, on the App Store and Google Play"></a></p>
