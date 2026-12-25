# Instructions for AI agents

Two different jobs. Pick yours:

- **The user wants this in their Unity project** → [Install it](#install-it). Work in *their* project, not here.
- **The user wants to change this repo** → [Work on this repo](#work-on-this-repo).

---

# Install it

Work in the user's Unity project: the folder with `Assets/`, `Packages/manifest.json` and `ProjectSettings/`. Ask for its path if you are not in it.

## 1. Add the package

In `Packages/manifest.json`, add to `"dependencies"`:

```json
"com.terrizzza.remoteplayer": "https://github.com/terrizzza/remote-player-for-unity.git?path=/Packages/com.terrizzza.remoteplayer"
```

Requires Unity 6 (`6000.0`) or newer: check `ProjectSettings/ProjectVersion.txt`.

## 2. Make input work

- If `"com.unity.inputsystem"` is not in `manifest.json`, add it with the version Unity offers for that Editor (e.g. `"1.11.2"`).
- In `ProjectSettings/ProjectSettings.asset`, `activeInputHandler` must be `1` (Input System) or `2` (Both). If it is `0`, set it to `2` so existing `Input.*` code keeps working. Tell the user Unity must restart for this to apply.
- Warn the user: code that reads the legacy Input Manager (`Input.GetKey`, `Input.touches`, `Input.acceleration`…) receives nothing from remote clients. Only Input System devices are injected. Grep `Assets/` for `Input.Get` / `Input.touch` and report what you find; do not rewrite it unless asked.

## 3. Verify

With the Editor open (it resolves packages on focus), from the same machine:

```sh
curl -s localhost:47801/control/status
```

JSON means the server is running. If the user changed the port in *Tools › Remote Player*, use port + 1.

## 4. Tell the user how to connect

- On the machine running Unity: `http://localhost:47801`. On a Mac this is also the fastest way, with hardware video.
- From any other device on the network: `http://<LAN-IP>:47801`. Find the IP for them (macOS: `ipconfig getifaddr en0`; Windows: `ipconfig`; Linux: `hostname -I`).

*Tools › Remote Player* shows the same address, the port and an optional token. If it goes choppy over Wi-Fi, tell them to lower the resolution with the gauge button.

It is meant for the local network. From outside, the way is a WireGuard or Tailscale tunnel. Never forward the ports on a router or expose them through a public proxy.

## Optional: native apps

Only if the user asks. The commands are in the [README](README.md#native-apps-optional). The Apple apps need a Mac with Xcode, Windows and Linux need Node.js, and Android needs its SDK. iOS needs the user's own Apple team and a unique bundle id: ask for them.

## Do not

- Do not commit secrets or the user's token: settings live in EditorPrefs, not in the project.
- Do not copy this repo's `Client/`, `docs/` or `tools/` into the Unity project.

---

# Control a running Editor

Useful in any project that has the package, to compile and test while Unity is not focused. Only from the same machine:

```sh
curl -s localhost:47801/control/<command>
```

| Command | Effect |
|---|---|
| `status` | `{"state","compiling","importing","compileErrors","pendingPlay","focused"}`. `state` is `editing`, `playing` or `paused`. |
| `refresh` | Import changed files and compile. |
| `play`, `stop` | `play` waits for a running compilation. |
| `save`, `recompile` | |
| `restart`, `quit` | Save first. While playing, `restart` only stops Play: send it again once `state` is `editing`. |

Commands return at once, before they run. Poll `status` until `compiling` and `importing` are `false`, then look at `compileErrors`. No answer for a few seconds is normal while Unity reloads.

- Send `stop` before editing scripts. Compiling during Play breaks most games.
- The user may be playing in another tab. If `state` is `playing` and you did not start it, ask before stopping it.

---

# Work on this repo

Read [docs/architecture.md](docs/architecture.md) before changing the package: it has the file map, the threads and the Unity quirks that explain code that looks odd. [docs/protocol.md](docs/protocol.md) lists every message and [docs/development.md](docs/development.md) covers building and testing.

| To change | Go to |
|---|---|
| Web interface | `Packages/com.terrizzza.remoteplayer/Web~/index.html` (no build step, reload the page) |
| Capture, pace, quality, connections | `Editor/RemotePlayerServer.cs` |
| H.264 | `Editor/RemotePlayerVideo.cs`, `Native~/RemotePlayerVideo.mm` |
| Taps, keys, gamepad | `Editor/RemoteInput.cs` |
| HTTP, WebSocket, `/control` | `Editor/RemotePlayerWeb.cs`, `Editor/RemotePlayerEditorControl.cs` |
| macOS and iOS apps | `Client/` (`project.yml` generates the Xcode project) |
| Windows and Linux app | `Client/Desktop/` (Electron around the web client) |
| Android app | `Client/Android/` (WebView around the web client, plus sensors) |

Rules:

- There is no Unity project here. Compile through a project that references the package with `file:`.
- Test with `python3 tools/protocol_test.py`. It enters and leaves Play in the open project.
- Only the main thread may touch Unity. Everything from the network goes through `inbox`.
- Every static field is lost when entering Play. Do not rely on them across it.
- No new dependencies.
- Changed the protocol? Update the server, `index.html` and `docs/protocol.md` together. Changed something users see? Update `README.md` and `README.es.md`.
- After rebuilding the native library, Unity must be restarted.
