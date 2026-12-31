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
"com.terrizzza.remoteplayer": "https://github.com/terrizzza/unity-remote-player.git?path=/Packages/com.terrizzza.remoteplayer"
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

*Tools › Remote Player* shows the same address, the port and an optional PIN. **There is no PIN by default**: anybody on the same network can watch, play and use the Editor commands, including closing Unity. Tell the user, and suggest a 4-digit PIN if they share the network. They set it in that window; do not choose it for them. If it goes choppy over Wi-Fi, tell them to lower the resolution with the gauge button.

It is meant for the local network. From outside, the way is a WireGuard or Tailscale tunnel. Never forward the ports on a router or expose them through a public proxy.

## Do not

- Do not commit secrets or the user's PIN: settings live in EditorPrefs, not in the project.
- Do not copy this repo's `docs/` or `tools/` into the Unity project.

---

# Control a running Editor

Useful in any project that has the package, to compile and test while Unity is not focused. Only from the same machine:

```sh
curl -s localhost:47801/control/<command>
```

| Command | Effect |
|---|---|
| `status` | `{"state","compiling","importing","compileErrors","pendingPlay","focused","unsaved"}`. `state` is `editing`, `playing` or `paused`. |
| `refresh` | Import changed files and compile. |
| `play`, `stop` | `play` waits for a running compilation. |
| `save`, `recompile` | |
| `restart`, `quit` | Save first. While playing, `restart` only stops Play: send it again once `state` is `editing`. If Unity stays open, `unsaved` in `status` says what could not be saved: tell the user. |

If the answer is a 401, the user has set a PIN: ask them for it and send it with `-H 'X-Pin: 1234'`. Do not guess: 5 wrong tries lock this computer out for a minute or more (429). Do not write it in files or logs.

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
| PIN, limit of tries, accepted names | `Editor/RemotePlayerAccess.cs` |
| HTTP, WebSocket, `/control` | `Editor/RemotePlayerWeb.cs`, `Editor/RemotePlayerEditorControl.cs` |

Rules:

- There is no Unity project here. Compile through a project that references the package with `file:`.
- Test with `python3 tools/protocol_test.py`. It enters and leaves Play in the open project. After touching access, also `tools/access_test.py`, without a PIN and with one. After touching save, restart or quit, `tools/quit_test.py`, with no other Editor open.
- Only the main thread may touch Unity. Everything from the network goes through `inbox`.
- Every static field is lost when entering Play. Do not rely on them across it.
- No new dependencies.
- No native or packaged clients: any device has a browser. They existed and were removed on purpose.
- Changed the protocol? Update the server, `index.html` and `docs/protocol.md` together. Changed something users see? Update `README.md` and `README.es.md`.
- After rebuilding the native library, Unity must be restarted.
