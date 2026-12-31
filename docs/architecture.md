# Architecture

[README](../README.md) · **Architecture** · [Protocol](protocol.md) · [Development](development.md)

An Editor-only package opens two ports inside Unity, streams the Game view's texture and writes the viewers' input into virtual Input System devices. There is no separate process and nothing goes into builds.

```mermaid
flowchart LR
  subgraph Unity["Unity Editor"]
    GV["Game view texture"] --> CAP["Scale on the GPU"]
    CAP -->|"AsyncGPUReadback"| JPG["JPEG, thread pool"]
    CAP -->|"Metal, no CPU copy"| VT["H.264, VideoToolbox"]
    AL["AudioListener"] --> PCM["PCM sound"]
    DEV["Virtual Input System devices"] --> GAME["Your game"]
  end
  JPG --> NET["47800 TCP · 47801 HTTP + WebSocket"]
  VT --> NET
  PCM --> NET
  NET <--> WEB["Browser"]
  NET -->|"input, commands"| DEV
```

## Files

Inside `Packages/com.terrizzza.remoteplayer/`. `RemotePlayerServer` is one static partial class split by topic.

| File | Responsibility |
|---|---|
| `Editor/RemotePlayerServer.cs` | Connections, the main loop (`Tick`), capture, JPEG, per-viewer pace and quality. Start here. |
| `Editor/RemotePlayerVideo.cs` | H.264: bindings to the native library and its sender thread. |
| `Editor/RemotePlayerAccess.cs` | The PIN, the limit of wrong tries and the names the server answers to. |
| `Editor/RemotePlayerWeb.cs` | HTTP, WebSocket, `/control/*`, the Game view's resolution list. |
| `Editor/RemotePlayerEditorControl.cs` | Editor commands, compile progress, refreshing and staying awake in the background. |
| `Editor/RemotePlayerAudio.cs` | Sound. `Runtime/RemotePlayerAudioTap.cs` is the component that taps the listener. |
| `Editor/RemoteInput.cs` | Input injection. |
| `Editor/RemotePlayerSettings.cs` | Settings and the *Tools › Remote Player* window. |
| `Web~/index.html` | The whole web client, one file without dependencies. |
| `Native~/RemotePlayerVideo.mm` | Source of `Editor/RemotePlayerVideo.dylib` (macOS). |

Unity ignores folders ending in `~`: `Web~` is served from disk and `Native~` is only source code.

Outside the package, `tools/protocol_test.py` is the end-to-end test. It uses the TCP port, 47800; the browser uses the other one.

## Threads

| Thread | Does |
|---|---|
| Editor main thread | Everything that touches Unity, inside `Tick`: commands, input, capture. |
| One per connection | Reads messages and queues them in `inbox` for the main thread. Only acknowledgements and pings are handled right there. |
| Thread pool | Encodes JPEG and sends it. |
| Video, sound | One sender each, for all viewers. |
| Tick | Wakes the Editor, twice per frame of the game, or every millisecond if the game sets no `targetFrameRate`. |

`EditorPrefs` and nearly every Unity API work only on the main thread, which is why values such as the PIN have a cached copy.

## A frame's journey

1. `Tick` takes each frame of the game exactly once, with no frame rate limit. Without a running game it refreshes the picture 60 times a second.
2. Each viewer is ready or not by itself: its unacknowledged frames, and its data limit. A slow viewer never holds back the others.
3. The Game view's texture is scaled on the GPU, halving it step by step when it shrinks a lot. A single big step makes edges shimmer.
4. **JPEG:** read back asynchronously, encoded once per distinct quality and sent. Viewers with the same size share the capture.
5. **H.264:** the texture is copied on the GPU into a pixel buffer that goes straight to the hardware encoder. There are two streams: one for viewers without limits and another for those with a limit, chosen or imposed by a slow network (`AdaptVideo`). The hardware cannot encode two full pictures at 120 fps, so the second only gets what the first leaves.
6. The viewer acknowledges it, which makes room for the next.

JPEG quality moves in steps of 10, at most once a second, because every change makes flat areas visibly jump. It drops when the viewer gets clearly less than 60 fps, or than the game's own rate if lower. It rises after 10 calm seconds, and that wait doubles each time rising did not work.

## Unity quirks worth knowing

Each of these cost a bug. Check here before "simplifying" the code.

**Input**

- With Unity in the background, its native queue silently drops queued input events. State is written straight into the devices, just after the game's own input update.
- A tap that starts and ends within one frame is invisible to games that poll. Only one press or release is delivered per game frame.
- A new device is only heard from the next frame on. Input waits for it, or the first tap would be lost.
- A finger that never lifts hides every later press. Each touch gets a fresh id, and everything is released when a viewer leaves.
- UI Toolkit ignores input while unfocused unless an internal switch, the one Unity Remote uses, is on.
- Input fields (uGUI, TextMeshPro, UI Toolkit) read IMGUI events, not Input System devices. Keys and text are also queued with `EditorGUIUtility.QueueGameViewInputEvent`.

**Picture**

- `ImageConversion.EncodeNativeArrayToJPG` only works on the main thread since Unity 6 and crashes elsewhere. `EncodeArrayToJPG` is safe.
- The Game view texture is upside down on Metal, Direct3D and Vulkan, but not on OpenGL (`SystemInfo.graphicsUVStartsAtTop`).
- While the game is paused, `AsyncGPUReadback` never completes by itself.
- Frame buffers are reused. Allocating about 10 MB per frame stalls the Editor when they are collected.
- Presenting Unity's own windows can cost half the GPU on a large display. There is no setting for that, so the native library intercepts it while nobody is using Unity.
- VideoToolbox does not declare that frames are never reordered, and browsers then hold back about a dozen. The library adds that declaration to the SPS.

**Editor**

- Entering Play reloads the domain: every static field, thread and socket starts over. State that must survive goes in `SessionState`.
- A loaded native library cannot be replaced until Unity restarts. `StartVideo` calls the newest function first, so an outdated library falls back to JPEG.
- Unfocused, the Editor sleeps and does not import assets. The package wakes it with an empty system event and refreshes by itself outside Play.
- Entering Play and resuming focus the Game view, which raises Unity and restores a minimized window. In the background, `KeepInBackground` makes Unity skip that step and does the rest of it: the Game tab, the start view (without it `Screen` has a wrong size in `Awake`) and what Stop goes back to.
- `SaveOpenScenes` opens a dialog for a scene without a file, even an untouched one, and so does saving over a read-only file. With nobody in front, that blocks Unity for good. `EditorApplication.Exit` is the opposite: it closes without asking and drops what is not saved. `SaveAll` avoids both.
- Leaving Play takes some frames. Until then the scenes as they were before Play cannot be saved, so `quit` waits.
- Unity may stop for seconds just before a domain reload while the ports still answer. Commands that arrive then go through `SessionState`.
- Mono's `ReuseAddress` also sets `SO_REUSEPORT` on macOS, which lets a second process take the same port. The option is set by hand.

**Browser**

- Chrome and Edge only have `VideoDecoder` on `localhost` or https. Opened by IP, `index.html` wraps each H.264 frame as a fragment of a live MP4 for a `<video>` (Media Source Extensions), which has no such rule. Safari has `VideoDecoder` everywhere. Firefox has neither good enough and gets JPEG.
- That `<video>` is shown directly, under a transparent canvas that takes the input. `requestVideoFrameCallback` is not called for every frame, so copying them to the canvas would lose half.
- An MP4 can only be freed up to a key frame, and the encoder makes them on demand, so the page asks for one every 20 MB.
- `/ws` and `/control/*` reject requests that come from other websites. A website can also point its own domain at this computer and pass for our page (DNS rebinding), so the `Host` header must be an IP address or a name that no website can own.
- The wrong tries survive entering Play in `SessionState`. Losing them in the domain reload would hand out new ones.

## Known shortcuts

Deliberate limits are marked `shortcut:` in the code, with when to upgrade each one:

```sh
grep -rn "shortcut:" Packages
```

---

<p align="center"><a href="https://pocketdunk.terrizzza.com/en/"><img src="../.github/pocket-dunk-firma.png" width="100%" alt="Pocket Dunk: Infinite Basketball, on the App Store and Google Play"></a></p>
