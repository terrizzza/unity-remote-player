<p align="center">
  <a href="https://pocketdunk.terrizzza.com/en/"><img src=".github/pocket-dunk-firma.png" width="100%" alt="Pocket Dunk: Infinite Basketball, on the App Store and Google Play"></a>
</p>

<p align="center"><img src=".github/icon.png" width="112" alt="Remote Player for Unity icon"></p>

<h1 align="center">Remote Player for Unity</h1>

<p align="center">
  Play and control the <b>Unity Editor</b> from any browser, Mac, iPhone or iPad on your network,<br>
  or embed it inside your agent IDE (ADE).<br>
  <b>English</b> · <a href="README.es.md">Español</a>
</p>

It streams only the Game view and sends your input back: keyboard, mouse, multitouch, gamepad and motion sensors. No screen sharing, and you never have to touch Unity's window.

<p align="center"><img src="docs/images/web-client.png" width="100%" alt="The web client: Pocket Dunk running in the Editor, with Unity's console docked on the right"></p>

> [!TIP]
> **🤖 Let your AI set it up.** Open your Unity project with your coding agent (Claude Code, Codex, Cursor…) and say:
>
> ```
> Look at this repo and set it up in my Unity project: https://github.com/terrizzza/remote-player-for-unity
> ```
>
> [`AGENTS.md`](AGENTS.md) has the exact steps for the agent.

## Quick start

**1. Install the package** (Unity 6 or newer): *Window › Package Manager › **+** › Install package from git URL…*

```
https://github.com/terrizzza/remote-player-for-unity.git?path=/Packages/com.terrizzza.remoteplayer
```

**2. Turn on the Input System.** Install `com.unity.inputsystem` and set *Project Settings › Player › Active Input Handling* to **Input System Package** or **Both**.

**3. Open it in a browser:**

| Where | Address |
|---|---|
| The computer running Unity | `http://localhost:47801` |
| Any other device on the network | `http://<IP of that computer>:47801` |

*Tools › Remote Player* shows the exact address. The server starts by itself whenever Unity opens.

## Where it works

| | Made for | Tested on |
|---|---|---|
| **Unity Editor** (the server) | Unity 6 on macOS, Windows or Linux | macOS with Apple silicon. **Windows and Linux are supported in code but have not been run yet**. |
| **Viewer** | Any device with a modern browser: Windows, macOS, Linux, Android, iPhone, iPad… | Chrome and Edge on Windows 11; Chrome, Firefox and WebKit (Safari's engine, at iPhone and iPad sizes) on macOS |

The package is C# and the web client is a single page, with nothing to install on the viewing device. The rest of the code in this repo is the [optional apps](#native-apps-optional).

## What the browser gives you

| Button | What it does |
|---|---|
| Play, Pause, Step | The same as in Unity. While scripts compile, Play waits and starts when they finish. |
| Fit to this window | The game takes the size of your window and follows it. For everybody: the last one to press it wins. Press again to go back. |
| Game view size | Unity's own resolution list. Changes it in the Editor, for everybody. |
| Picture quality | Resolution (1080p to 360p) and data limit (40 to 2 Mb/s), **for this browser only**. |
| Mouse = touch | On by default: clicks reach the game as touches. Turn it off to send a mouse. |
| Sound | Off by default, and off again on each visit because browsers require a click. |
| Editor actions | Refresh assets, save all, recompile, restart Unity. |
| Console | Unity's console: search, filters, grouping. Follows its *Clear on Play* setting. Dock it left, right, top or bottom, and drag to resize. |

Several people can watch at once. All of them can control the game.

### Embed it in your agent IDE

The player is a normal web page, so it fits anywhere a web page does: the browser panel of an ADE (agent IDE) such as Orca or Cursor, a dashboard, or an `<iframe>`. Open `http://localhost:47801` there and play the game next to your agent, which can compile and press Play [over HTTP](#for-scripts-and-ai-agents).

```html
<iframe src="http://localhost:47801" allow="autoplay; fullscreen; gamepad"></iframe>
```

### A window of its own

To get it in a window of its own, without browser bars:

```sh
msedge --app=http://<IP>:47801                                # Windows
open -na "Google Chrome" --args --app=http://<IP>:47801       # macOS
```

## Speed

| Viewer | Picture | Up to |
|---|---|---|
| Browser on the same Mac, at `localhost` | Hardware H.264, full resolution | No limit. Measured: 120 fps, about 20 ms of delay |
| [Windows and Linux app](#windows-and-linux), over the network | Hardware H.264, full resolution | No limit. Measured on Windows 11: 120 fps and 14 Mb/s at 640×1124 |
| Everything else: browsers on the network, the other apps, Unity on Windows or Linux | JPEG | No limit: whatever the network, the CPU and the viewer can take |

Measured on an M4 with a 1320×2868 game. Browsers only let secure pages decode video in hardware, and `localhost` counts as one while a LAN address does not. The Windows and Linux app does not have that restriction. If you open this same Mac's LAN address, the server sends you to `localhost`.

**Choppy over Wi-Fi?** Lower the resolution first, to 720p or 540p. A data limit is for poor connections: JPEG pays for it in frames. Without a limit, the server already lowers the JPEG quality when the network cannot keep up.

**Unity can stay covered or minimized.** While someone is watching and Unity is in the background, on Mac the package slows down the repainting of Unity's own windows, which goes back to normal when Unity comes to the front. The game's frame rate is never touched. Pressing Play or resuming no longer brings Unity to the front or restores it if minimized, on Mac, Windows or Linux.

## Input

The package creates virtual **Input System** devices: keyboard, mouse, touchscreen, gamepad, accelerometer, gyroscope and attitude sensor. `Keyboard.current`, `InputAction`, `EnhancedTouch`, uGUI with `InputSystemUIInputModule` and UI Toolkit all see them.

> [!WARNING]
> The **old Input Manager** (`Input.GetKey`, `Input.touches`, `Input.acceleration`…) cannot be injected. Code that reads it receives nothing.

## Settings

*Tools › Remote Player*. They are stored on your computer, not in the project, so they never dirty your repo.

| Setting | Default | |
|---|---|---|
| Server enabled | On | |
| Port | 47800 | Swift apps. The browser, Electron and Android use the next one, 47801. |
| Token | Empty | If set, every viewer has to enter it. |
| JPEG quality | 70 | The highest it may reach on the network. |
| Max width | 1280 | For network viewers that get JPEG. |

## Native apps (optional)

In [`Client/`](Client). None is needed: the browser does the job.

### Apple

SwiftUI clients for macOS 14 and iOS/iPadOS 17 or newer. They add native multitouch (up to 10 fingers) and motion sensors. They have no sound and no H.264 yet. You need Xcode.

**macOS**, no Apple account needed:

```sh
cd Client
xcodebuild -project RemotePlayer.xcodeproj -scheme RemotePlayerMac -configuration Release -derivedDataPath build build
open "build/Build/Products/Release/Remote Player for Unity.app"
```

**iPhone and iPad**: open `Client/RemotePlayer.xcodeproj`, pick the **RemotePlayeriOS** target and, in *Signing & Capabilities*, choose your team and a *Bundle Identifier* of your own. Then run it on your device. From the terminal:

```sh
xcodebuild -project Client/RemotePlayer.xcodeproj -scheme RemotePlayeriOS -destination 'generic/platform=iOS' \
  -allowProvisioningUpdates DEVELOPMENT_TEAM=<TEAM_ID> PRODUCT_BUNDLE_IDENTIFIER=com.yourname.remoteplayer build
```

### Windows and Linux

The web client in an Electron window. It gets H.264 over the network, remembers the address, starts with sound and leaves browser shortcuts to the game. F10 changes computer and F11 is full screen. You need Node.js.

```sh
cd Client/Desktop
npm install
npm start          # try it
npm run dist       # portable .exe and .AppImage for x64, in dist/
```

### Android

The web client in a full-screen app, for Android 11 or newer. It adds motion sensors and starts with sound. Back changes computer. You need JDK 17 or newer and the Android SDK, with `ANDROID_HOME` pointing at it.

```sh
cd Client/Android
./gradlew assembleDebug
adb install app/build/outputs/apk/debug/app-debug.apk
```

> [!NOTE]
> The Windows app has been tested on Windows 11 over the network. The Linux and Android ones build, but have not been run on those systems yet.

## For scripts and AI agents

From the computer running Unity, even with its window in the background or the Mac locked:

```sh
curl localhost:47801/control/status    # {"state":"editing","compiling":false,…}
curl localhost:47801/control/play      # also: stop, refresh, save, recompile, restart, quit
```

## Security

It is a development tool **for your local network**:

- Only private addresses can connect: LAN, link-local, loopback, and 100.64.0.0/10, which Tailscale uses.
- To use it from outside, set up a WireGuard (or Tailscale) tunnel to your network and open the same address. **Do not forward the ports on your router.**
- Traffic is not encrypted and the token is optional. On a network you share with strangers, set one.
- `/control/*` only answers the computer running Unity, and other websites cannot use your browser to reach the Editor.
- It only exists in the Editor. Nothing ends up in your builds.

## Troubleshooting

| Problem | Fix |
|---|---|
| It does not connect | Same network, the address shown in *Tools › Remote Player*, and a firewall that lets Unity accept connections. |
| I see the game but input does nothing | Install the Input System and set *Active Input Handling* to *Input System Package* or *Both*. |
| It asks for a token | Enter the one in *Tools › Remote Player*, or clear it there. |
| Under 60 fps on the same Mac after updating | Restart Unity. It cannot replace the video library while it is open. |
| Fewer fps than expected | The package sets no limit, but the game may: look for `Application.targetFrameRate` and `QualitySettings.vSyncCount`. A game with no limit of its own can also fill the GPU and add delay. Look at your GPU load. Large monitors and other videos playing compete with the game. |

## Limitations

- H.264 needs Unity on a Mac and is only for browsers on that Mac and the Windows and Linux app. They all share one stream, at the lowest limits any of them chose.
- Sensor axes arrive as CoreMotion reports them, not remapped to Unity's conventions.
- The iOS app does not send a physical keyboard.

## Documentation

| | |
|---|---|
| [Architecture](docs/architecture.md) | How it works inside, file by file, and the Unity quirks behind each decision. |
| [Protocol](docs/protocol.md) | Every message, to write your own client. |
| [Development](docs/development.md) | Set up, test, add buttons, rebuild the native library. |
| [AGENTS.md](AGENTS.md) · [llms.txt](llms.txt) | For AI agents. |

## License

[MIT](LICENSE)

---

<p align="center">
  <b>Did it help? Try Pocket Dunk, by the same author. Free on iOS and Android.</b><br><br>
  <a href="https://pocketdunk.terrizzza.com/en/"><img src=".github/pocket-dunk-firma.png" width="100%" alt="Pocket Dunk: Infinite Basketball, on the App Store and Google Play"></a><br>
  <a href="https://apps.apple.com/app/pocket-dunk/id6794721248">App Store</a> · <a href="https://play.google.com/store/apps/details?id=com.terrizzza.pocketdunk">Google Play</a> · <a href="https://pocketdunk.terrizzza.com/en/">pocketdunk.terrizzza.com</a>
</p>
