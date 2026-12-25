# Development

[README](../README.md) · [Architecture](architecture.md) · [Protocol](protocol.md) · **Development**

## Set up

This repo has no Unity project of its own. Clone it and point any Unity 6 project that has the Input System at your copy, in its `Packages/manifest.json`:

```json
"com.terrizzza.remoteplayer": "file:/path/to/remote-player-for-unity/Packages/com.terrizzza.remoteplayer"
```

Edits then compile in that project directly.

## The loop

Unity does not need to be in front:

```sh
curl localhost:47801/control/stop       # first, if it is playing
curl localhost:47801/control/refresh    # compile
curl localhost:47801/control/status     # until compiling and importing are false; check compileErrors
curl localhost:47801/control/play
```

Always leave Play before compiling: Unity reloads the domain mid-game and most games break. Changes to `Web~/index.html` need no compilation, only reloading the page.

Unity's log is `~/Library/Logs/Unity/Editor.log` on macOS and `%LOCALAPPDATA%\Unity\Editor\Editor.log` on Windows.

## Test

With the Editor open:

```sh
python3 tools/protocol_test.py [host] [port] [token]
```

It checks the stream, Play and Stop, picture limits, every kind of input, and pause. It enters and leaves Play in the open project, so do not run it while somebody is playing.

There are no other automatic tests. After touching the picture, check by hand: a browser at `localhost` (H.264), another device (JPEG), Unity in the background, pausing, and entering and leaving Play.

## Add a button to the web client

The toolbar is made of modules, in the *Toolbar modules* section of `index.html`:

```js
tool("right", button("save", "Save all", icons.editor, () => send({ t: "cmd", c: "save" })));
```

- `tool(side, element, update?)` places it. `update({ connected, state, touchMode })` runs on every refresh.
- `menu(id, title, icon, items, pick)` makes a drop-down. `items()` returns `[value, label, selected]` rows. A `null` value makes a heading.
- `window.RP` exposes the same functions to other scripts.

## Rebuild the native library

Only for changes in `Native~/`. It needs a Mac with Xcode:

```sh
Packages/com.terrizzza.remoteplayer/Native~/build.sh "/path/to/Unity.app"
```

It makes a universal binary (Apple silicon and Intel). Restart Unity afterwards. If you add an exported function, call the newest one first in `StartVideo`, so that an Editor with the old library falls back to JPEG.

## Native apps

`Client/RemotePlayer.xcodeproj` is generated from `Client/project.yml` with [XcodeGen](https://github.com/yonaskolb/XcodeGen). After adding files or settings, edit the `.yml` and run `xcodegen` inside `Client/`. The build commands are in the [README](../README.md#native-apps-optional).

The Electron and Android apps call `toggleSound`, `send`, `sound` and `state` of `index.html` by name: keep them when you change it.

## Conventions

- Smallest change that solves the whole problem. No new dependencies: the package, the web client and the test have none. Electron stays inside `Client/Desktop/`.
- Comments explain what the code cannot show, usually a Unity quirk.
- A deliberate limit gets `shortcut: <the limit>, <when to upgrade>`.
- New files in the package need their `.meta`. Let Unity create it.
- A change in the protocol touches the server, `index.html`, [`protocol.md`](protocol.md) and, if they use it, the Swift apps.
- User-facing changes go in both READMEs.

---

<p align="center"><a href="https://pocketdunk.terrizzza.com/en/"><img src="../.github/pocket-dunk-firma.png" width="100%" alt="Pocket Dunk: Infinite Basketball, on the App Store and Google Play"></a></p>
